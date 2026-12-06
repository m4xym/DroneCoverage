#nullable enable

using DroneCoverage.Core;
using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

using GridMap = DroneCoverage.Core.GridMap;

public partial class SurveyFlight : SimulationController
{
    private const int Subdivision = SurveyLandscape.TilesPerCell;
    private const float CellSize = SurveyLandscape.CellSize;
    private const float TileSize = CellSize / Subdivision;
    private const float FlightAltitude = 16f;
    private const float GroundBottom = -12f;
    private const int SensorLimit = 64;

    [ExportGroup("Survey flight")]

    [Export(PropertyHint.Range, "2,24,0.5")]
    public float SensorRadius { get; set; } = 9f;

    // Zero uses the inherited StepTimer interval.
    [Export(PropertyHint.Range, "0,150,1")]
    public float FlightSpeed { get; set; }

    [Export]
    public bool IncludeLandscapeFeatures { get; set; } = true;

    private readonly SurveyLandscape template = new();
    private readonly Vector2[] sensorPositions = new Vector2[SensorLimit];
    private readonly Color[] sensorColors = new Color[SensorLimit];

    private GridMap navigation = null!;
    private SurveyGround[,] terrain = null!;
    private bool[,] walls = null!;
    private MultiMesh surveyTiles = null!;
    private ShaderMaterial surveyMaterial = null!;
    private Camera3D surveyCamera = null!;
    private Label hud = null!;
    private ScenarioRun? surveyRun;

    private Node3D[] aircraft = Array.Empty<Node3D>();
    private Vector2[] positions = Array.Empty<Vector2>();
    private Vector2[] segmentStarts = Array.Empty<Vector2>();
    private Vector2[] segmentEnds = Array.Empty<Vector2>();
    private bool[] scanning = Array.Empty<bool>();

    // Zero means unseen. Positive values identify the first observer.
    // A shared tile keeps its first observer and a separate shared flag.
    private byte[] firstObserver = Array.Empty<byte>();
    private bool[] seenBySeveral = Array.Empty<bool>();

    private int observed;
    private int sharedTiles;
    private int displayedTick;
    private double tickDuration;
    private double segmentElapsed;
    private bool inFlight;
    private bool angledView;
    private string eventText = "";

    private int TileColumns => MapWidth * Subdivision;
    private int TileRows => MapHeight * Subdivision;
    private float WorldWidth => MapWidth * CellSize;
    private float WorldDepth => MapHeight * CellSize;

    public override void _Ready()
    {
        hud = GetNode<Label>("Progress");
        surveyCamera = GetNode<Camera3D>("Camera3D");
        var timer = GetNode<Godot.Timer>("StepTimer");
        timer.Stop();

        GetNode<MeshInstance3D>("Ground").Hide();
        GetNode<Node3D>("Drone1").Hide();

        angledView = StartAngled;
        tickDuration = FlightSpeed > 0f ? CellSize / FlightSpeed : timer.WaitTime;

        try
        {
            if (MapWidth < 1 || MapHeight < 1 || tickDuration <= 0)
                throw new ArgumentException("Map dimensions and tick duration must be positive.");

            GridCell[] starts = VoronoiStarts
                .Select(p => new GridCell(p.X, p.Y))
                .ToArray();

            BuildNavigation(starts);
            BuildTerrain();
            BuildLandmarks();
            FitSurveyCamera();
            GetViewport().SizeChanged += FitSurveyCamera;

            if (Strategy == AllocationStrategy.VoronoiPreview)
            {
                ShowPreview(starts);
                return;
            }

            GridCell[][] routes = PlanSurveyRoutes(starts);
            ValidateFleetSize(routes.Length);

            surveyRun = new ScenarioRun(
                navigation, routes, FailedDroneNumber,
                FailedDroneNumber == 0 ? null : FailureTick, EnableRecovery);

            CreateAircraft(routes.Select(route => route[0]).ToArray());

            for (int i = 0; i < aircraft.Length; i++)
            {
                // The spawn position is observed at time zero.
                Observe(i, positions[i], positions[i]);
                scanning[i] = !surveyRun.Fleet.IsFailed(i);
            }

            UpdateSensors();
            FinishTick();
        }
        catch (Exception error) when (
            error is ArgumentException or InvalidOperationException or OverflowException)
        {
            inFlight = false;
            hud.Text = $"Cannot start survey\n{error.Message}";
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        while (inFlight && delta > 0)
        {
            double available = tickDuration - segmentElapsed;
            double used = Math.Min(delta, available);
            segmentElapsed += used;
            delta -= used;

            bool arrived = used >= available;
            float fraction = arrived ? 1f : (float)(segmentElapsed / tickDuration);

            for (int i = 0; i < aircraft.Length; i++)
            {
                Vector2 previous = positions[i];
                Vector2 next = segmentStarts[i].Lerp(segmentEnds[i], fraction);

                if (scanning[i] && next != previous)
                    Observe(i, previous, next);

                positions[i] = next;
                PlaceAircraft(i);
            }

            if (arrived)
                FinishTick();
        }

        if (aircraft.Length > 0 && surveyRun != null)
            UpdateSensors();
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is InputEventKey
            { Pressed: true, Echo: false, Keycode: Key.V })
        {
            angledView = !angledView;
            FitSurveyCamera();
            GetViewport().SetInputAsHandled();
        }
    }

    private void BuildNavigation(GridCell[] starts)
    {
        bool seeded = MapLayout is FieldLayout.SeededPassage or FieldLayout.SeededWoodland;
        GridMap baseMap;
        IReadOnlySet<GridCell> trees;

        if (seeded)
        {
            var generated = ScenarioMap.Generate(
                MapWidth, MapHeight, MapLayout, MapSeed, starts);

            baseMap = generated.Map;
            trees = generated.Trees;
        }
        else
        {
            var manualTrees = TreeCells.Select(p => new GridCell(p.X, p.Y)).ToHashSet();
            baseMap = ScenarioMap.Create(MapWidth, MapHeight, MapLayout, manualTrees);
            trees = manualTrees;
        }

        terrain = new SurveyGround[MapWidth, MapHeight];
        walls = new bool[MapWidth, MapHeight];
        var blocked = new List<GridCell>();

        for (int row = 0; row < MapHeight; row++)
        {
            for (int column = 0; column < MapWidth; column++)
            {
                var cell = new GridCell(column, row);
                SurveyGround kind = SurveyGround.Open;

                if (IncludeLandscapeFeatures)
                    kind = template.GroundAt(TemplateCell(cell));

                if (!baseMap.IsTraversable(cell))
                {
                    if (trees.Contains(cell))
                    {
                        kind = SurveyGround.Woodland;
                    }
                    else
                    {
                        walls[column, row] = true;
                        kind = SurveyGround.Building;
                    }
                }

                // Preserve the wall's actual crossing when terrain is overlaid.
                if (MapLayout == FieldLayout.WallWithGap &&
                    column == (MapWidth - 1) / 2 && baseMap.IsTraversable(cell))
                {
                    kind = SurveyGround.Open;
                }

                terrain[column, row] = kind;
                if (kind != SurveyGround.Open)
                    blocked.Add(cell);
            }
        }

        navigation = new GridMap(MapWidth, MapHeight, blocked);
    }

    private GridCell TemplateCell(GridCell cell) =>
        new(
            (int)((cell.Column + 0.5) * SurveyLandscape.Width / MapWidth),
            (int)((cell.Row + 0.5) * SurveyLandscape.Height / MapHeight));

    private Vector2 CellPoint(GridCell cell) =>
        new(
            (cell.Column + 0.5f) * CellSize - WorldWidth / 2f,
            (cell.Row + 0.5f) * CellSize - WorldDepth / 2f);

    private Vector2 TilePoint(int x, int y) =>
        new(
            (x + 0.5f) * TileSize - WorldWidth / 2f,
            (y + 0.5f) * TileSize - WorldDepth / 2f);

    private float HeightAt(Vector2 p, GridCell cell)
    {
        SurveyGround kind = terrain[cell.Column, cell.Row];

        if (kind == SurveyGround.Building)
            return 1.25f;

        GridCell source = TemplateCell(cell);
        if (IncludeLandscapeFeatures && kind == template.GroundAt(source))
        {
            var scaled = new Vector2(
                p.X * SurveyLandscape.WorldWidth / WorldWidth,
                p.Y * SurveyLandscape.WorldDepth / WorldDepth);

            return template.SurfaceHeight(scaled, source);
        }

        return 1f;
    }

    private GridCell[][] PlanSurveyRoutes(GridCell[] starts)
    {
        if (Strategy == AllocationStrategy.ObstacleTreeWalk)
        {
            ValidateStarts(starts);
            return ObstacleCoveragePlanner.Plan(navigation, starts);
        }

        var open = new GridMap(MapWidth, MapHeight);
        GridCell[][] preferred;

        switch (Strategy)
        {
            case AllocationStrategy.RowBands:
                preferred = RowBandPlanner.Plan(open, DroneCount);
                break;

            case AllocationStrategy.ContiguousSweep:
                preferred = ContiguousSweepPlanner.Plan(open, DroneCount);
                break;

            case AllocationStrategy.VoronoiTreeWalk:
                ValidateStarts(starts);
                preferred = VoronoiTreeWalkPlanner.Plan(open, starts);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(Strategy));
        }

        return preferred.Select(ConnectRoute).ToArray();
    }

    private static void ValidateFleetSize(int count)
    {
        if (count < 1 || count > SensorLimit)
            throw new ArgumentException($"Choose between 1 and {SensorLimit} drones.");
    }

    private void ValidateStarts(GridCell[] starts)
    {
        ValidateFleetSize(starts.Length);
        var unique = new HashSet<GridCell>();

        foreach (GridCell start in starts)
        {
            if (!navigation.IsTraversable(start))
                throw new ArgumentException($"Drone start {start} is blocked or outside the map.");

            if (!unique.Add(start))
                throw new ArgumentException($"Two drones have the same start {start}.");
        }
    }

    private GridCell[] ConnectRoute(GridCell[] preferred)
    {
        var route = new List<GridCell>();

        foreach (GridCell target in preferred)
        {
            if (!navigation.IsTraversable(target))
                continue;

            if (route.Count == 0)
            {
                route.Add(target);
                continue;
            }

            GridCell from = route[^1];
            int distance = Math.Abs(from.Column - target.Column)
                + Math.Abs(from.Row - target.Row);

            if (distance == 1)
                route.Add(target);
            else if (distance > 1)
                AppendDetour(from, target, route);
        }

        if (route.Count == 0)
            throw new InvalidOperationException("A drone's assigned region has no open cells.");

        return route.ToArray();
    }

    private void AppendDetour(GridCell from, GridCell target, List<GridCell> route)
    {
        var parent = new Dictionary<GridCell, GridCell> { [from] = from };
        var queue = new Queue<GridCell>();
        queue.Enqueue(from);

        while (queue.TryDequeue(out GridCell current))
        {
            if (current == target)
            {
                var path = new Stack<GridCell>();
                for (GridCell p = target; p != from; p = parent[p])
                    path.Push(p);

                route.AddRange(path);
                return;
            }

            foreach (GridCell next in navigation.Neighbors(current))
            {
                if (parent.TryAdd(next, current))
                    queue.Enqueue(next);
            }
        }

        throw new InvalidOperationException(
            $"No route from {from} to {target}. Check the layout and terrain combination.");
    }

    private void CreateAircraft(GridCell[] starts)
    {
        int count = starts.Length;
        var scene = GD.Load<PackedScene>("res://scenes/Drone.tscn");

        aircraft = new Node3D[count];
        positions = new Vector2[count];
        segmentStarts = new Vector2[count];
        segmentEnds = new Vector2[count];
        scanning = new bool[count];

        for (int i = 0; i < count; i++)
        {
            if (i == 0)
            {
                aircraft[i] = GetNode<Node3D>("Drone1");
            }
            else
            {
                aircraft[i] = scene.Instantiate<Node3D>();
                aircraft[i].Name = $"Drone{i + 1}";
                AddChild(aircraft[i]);
                aircraft[i].Scale = aircraft[0].Scale;
            }

            positions[i] = CellPoint(starts[i]);
            segmentStarts[i] = positions[i];
            segmentEnds[i] = positions[i];
            aircraft[i].Show();
            PlaceAircraft(i);
        }
    }

    private void PlaceAircraft(int i)
    {
        Vector2 position = positions[i];
        aircraft[i].Position = new Vector3(position.X, FlightAltitude, position.Y);

        Vector2 direction = segmentEnds[i] - segmentStarts[i];
        if (direction.LengthSquared() > 0f)
            aircraft[i].Rotation = new Vector3(
                0f, Mathf.Atan2(-direction.X, -direction.Y), 0f);
    }

    private void FinishTick()
    {
        ScenarioRun run = surveyRun!;
        var fleet = run.Fleet;
        displayedTick = fleet.Tick;

        for (int i = 0; i < aircraft.Length; i++)
            scanning[i] = !fleet.IsFailed(i);

        if (run.FailureApplied)
            eventText = $"Drone{FailedDroneNumber} stopped at tick {FailureTick}";

        if (run.RecoveryStartTick is int recoveryTick)
            eventText = $"Drone{FailedDroneNumber} stopped at tick {FailureTick}" +
                $"    |    Recovery started at tick {recoveryTick}";

        inFlight = !fleet.IsFinished;
        UpdateHud();
        UpdateSensors();

        if (!inFlight)
            return;

        // Compute the next grid transition now. Expose its failure or recovery
        // effects only after the aircraft have physically reached that tick.
        Array.Copy(positions, segmentStarts, positions.Length);
        run.Advance();

        for (int i = 0; i < aircraft.Length; i++)
            segmentEnds[i] = CellPoint(fleet.Position(i));

        segmentElapsed = 0;
    }

    private void Observe(int drone, Vector2 from, Vector2 to)
    {
        int Column(float x) => Mathf.Clamp(
            Mathf.FloorToInt((x + WorldWidth / 2f) / TileSize), 0, TileColumns - 1);
        int Row(float y) => Mathf.Clamp(
            Mathf.FloorToInt((y + WorldDepth / 2f) / TileSize), 0, TileRows - 1);

        int left = Column(Mathf.Min(from.X, to.X) - SensorRadius);
        int right = Column(Mathf.Max(from.X, to.X) + SensorRadius);
        int top = Row(Mathf.Min(from.Y, to.Y) - SensorRadius);
        int bottom = Row(Mathf.Max(from.Y, to.Y) + SensorRadius);

        Vector2 segment = to - from;
        float lengthSquared = segment.LengthSquared();
        float radiusSquared = SensorRadius * SensorRadius;
        byte observer = (byte)(drone + 1);

        for (int y = top; y <= bottom; y++)
        {
            for (int x = left; x <= right; x++)
            {
                int index = y * TileColumns + x;
                if (firstObserver[index] == observer || seenBySeveral[index])
                    continue;

                if (terrain[x / Subdivision, y / Subdivision] != SurveyGround.Open)
                    continue;

                Vector2 center = TilePoint(x, y);
                float t = lengthSquared == 0f ? 0f :
                    Mathf.Clamp((center - from).Dot(segment) / lengthSquared, 0f, 1f);

                if (center.DistanceSquaredTo(from + t * segment) > radiusSquared)
                    continue;

                if (firstObserver[index] == 0)
                {
                    firstObserver[index] = observer;
                    observed++;
                    surveyTiles.SetInstanceColor(index, FleetColor(drone).Darkened(0.32f));
                }
                else
                {
                    seenBySeveral[index] = true;
                    sharedTiles++;
                    surveyTiles.SetInstanceColor(index, new Color("#b297d8"));
                }
            }
        }
    }

    private static Color FleetColor(int index) => index switch
    {
        0 => new Color("#35d6cd"),
        1 => new Color("#ffb64a"),
        _ => Color.FromHsv((0.62f + (index - 2) * 0.618034f) % 1f, 0.64f, 0.95f)
    };

    private void UpdateSensors()
    {
        int count = 0;

        for (int i = 0; i < aircraft.Length; i++)
        {
            if (!scanning[i])
                continue;

            sensorPositions[count] = positions[i];
            sensorColors[count] = FleetColor(i);
            count++;
        }

        surveyMaterial.SetShaderParameter("sensor_positions", sensorPositions);
        surveyMaterial.SetShaderParameter("sensor_colors", sensorColors);
        surveyMaterial.SetShaderParameter("sensor_count", count);
    }

    private void ShowPreview(GridCell[] starts)
    {
        ValidateStarts(starts);
        int[,] owners = VoronoiPartition.AssignOwners(new GridMap(MapWidth, MapHeight), starts);

        for (int y = 0; y < TileRows; y++)
        {
            for (int x = 0; x < TileColumns; x++)
            {
                int column = x / Subdivision;
                int row = y / Subdivision;

                if (terrain[column, row] == SurveyGround.Open)
                    surveyTiles.SetInstanceColor(
                        y * TileColumns + x, FleetColor(owners[column, row]).Darkened(0.32f));
            }
        }

        CreateAircraft(starts);
        hud.Text = $"Voronoi allocation preview    |    {starts.Length} drones\nV   Toggle view";
    }

    private void BuildTerrain()
    {
        int count = checked(TileColumns * TileRows);
        firstObserver = new byte[count];
        seenBySeveral = new bool[count];

        surveyMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://shaders/survey_fleet.gdshader")
        };
        surveyMaterial.SetShaderParameter("sensor_radius", SensorRadius);

        surveyTiles = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new BoxMesh { Size = Vector3.One, Material = surveyMaterial },
            InstanceCount = count
        };

        for (int y = 0; y < TileRows; y++)
        {
            for (int x = 0; x < TileColumns; x++)
            {
                var cell = new GridCell(x / Subdivision, y / Subdivision);
                Vector2 point = TilePoint(x, y);
                float top = HeightAt(point, cell);
                float height = top - GroundBottom;
                var scale = new Vector3(TileSize, height, TileSize);
                var center = new Vector3(point.X, GroundBottom + height / 2f, point.Y);
                int index = y * TileColumns + x;

                surveyTiles.SetInstanceTransform(index,
                    new Transform3D(Basis.Identity.Scaled(scale), center));

                Color color = terrain[cell.Column, cell.Row] switch
                {
                    SurveyGround.Mountain when top > 28f => new Color("#c1c3b6"),
                    SurveyGround.Mountain => new Color("#867d71"),
                    SurveyGround.Gorge => new Color("#485e68"),
                    SurveyGround.Woodland => new Color("#496a46"),
                    SurveyGround.Building => new Color("#77776d"),
                    _ => new Color("#718768")
                };
                surveyTiles.SetInstanceColor(index, color);
            }
        }

        AddChild(new MultiMeshInstance3D
        {
            Name = "SurveyTerrain",
            Multimesh = surveyTiles,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private void BuildLandmarks()
    {
        var trunk = new CylinderMesh
        {
            TopRadius = 0.5f, BottomRadius = 0.8f, Height = 5f,
            RadialSegments = 7, Material = Surface("#755438")
        };
        var canopy = new CylinderMesh
        {
            TopRadius = 0f, BottomRadius = 3.4f, Height = 8f,
            RadialSegments = 8, Material = Surface("#365d41")
        };
        var wall = new BoxMesh
        {
            Size = new Vector3(CellSize, 5f, CellSize),
            Material = Surface("#aa9682")
        };

        var built = new bool[MapWidth, MapHeight];

        for (int row = 0; row < MapHeight; row++)
        {
            for (int column = 0; column < MapWidth; column++)
            {
                var cell = new GridCell(column, row);
                Vector2 p = CellPoint(cell);
                float h = HeightAt(p, cell);

                if (walls[column, row])
                {
                    AddLandmark(wall, new Vector3(p.X, h + 2.5f, p.Y));
                }
                else if (terrain[column, row] == SurveyGround.Woodland)
                {
                    AddLandmark(trunk, new Vector3(p.X, h + 2.5f, p.Y));
                    AddLandmark(canopy, new Vector3(p.X, h + 7f, p.Y));
                }
                else if (BuildingAt(column, row))
                {
                    int width = 1;
                    while (BuildingAt(column + width, row))
                        width++;

                    int depth = 1;
                    while (row + depth < MapHeight &&
                        Enumerable.Range(column, width).All(x => BuildingAt(x, row + depth)))
                        depth++;

                    for (int y = row; y < row + depth; y++)
                        for (int x = column; x < column + width; x++)
                            built[x, y] = true;

                    float cx = p.X + (width - 1) * CellSize / 2f;
                    float cz = p.Y + (depth - 1) * CellSize / 2f;
                    float height = 9f + column % 3 * 2f;

                    AddLandmark(new BoxMesh
                    {
                        Size = new Vector3(width * CellSize - 3f, height, depth * CellSize - 3f),
                        Material = Surface("#b6a38b")
                    }, new Vector3(cx, h + height / 2f, cz));

                    AddLandmark(new BoxMesh
                    {
                        Size = new Vector3(width * CellSize - 1.5f, 1.2f, depth * CellSize - 1.5f),
                        Material = Surface("#705b54")
                    }, new Vector3(cx, h + height + 0.6f, cz));
                }
            }
        }

        bool BuildingAt(int x, int y) =>
            x < MapWidth && y < MapHeight && !built[x, y] &&
            !walls[x, y] && terrain[x, y] == SurveyGround.Building;
    }

    private static StandardMaterial3D Surface(string hex) =>
        new() { AlbedoColor = new Color(hex), Roughness = 1f };

    private void AddLandmark(Mesh mesh, Vector3 position) =>
        AddChild(new MeshInstance3D { Mesh = mesh, Position = position });

    private void FitSurveyCamera()
    {
        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        if (viewport.X <= 0 || viewport.Y <= 0)
            return;

        var focus = new Vector3(0, 14f, 0);
        Vector3 direction = angledView
            ? new Vector3(0.32f, 1.15f, 0.85f).Normalized()
            : Vector3.Up;

        var bounds = new Vector3(WorldWidth + 8f, 58f, WorldDepth + 8f);
        float distance = bounds.Length() + 32f;

        surveyCamera.Position = focus + direction * distance;
        surveyCamera.LookAt(ToGlobal(focus), angledView ? Vector3.Up : Vector3.Forward);
        surveyCamera.Projection = Camera3D.ProjectionType.Orthogonal;
        surveyCamera.KeepAspect = Camera3D.KeepAspectEnum.Height;
        surveyCamera.Far = distance * 2f;
        float width = surveyCamera.Basis.X.Abs().Dot(bounds);
        float height = surveyCamera.Basis.Y.Abs().Dot(bounds);
        surveyCamera.Size = 1.05f * Mathf.Max(height, width * viewport.Y / viewport.X);
    }

    private void UpdateHud()
    {
        int target = navigation.TraversableCellCount * Subdivision * Subdivision;
        int active = scanning.Count(value => value);

        hud.Text =
            $"{Strategy}    |    {(inFlight ? "Flying" : "Routes complete")}\n" +
            $"Drones active   {active} / {aircraft.Length}    |    Tick {displayedTick}\n" +
            $"Observed ground   {observed:N0} / {target:N0}    " +
            $"({100.0 * observed / target:F1}%)\n" +
            $"Seen by multiple drones   {sharedTiles:N0}\n" +
            (eventText.Length > 0 ? eventText + "\n" : "") +
            "V   Toggle view";
    }
}
