#nullable enable

using DroneCoverage.Core;
using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

using GridMap = DroneCoverage.Core.GridMap;

public partial class SurveyFlight : Node3D
{
    private const int DroneCount = 2;
    private const float FlightAltitude = 16f;
    private const float TerrainBottom = -12f;

    private static readonly Color[] DroneColors =
    {
        new("#35d6cd"),
        new("#ffb64a")
    };

    private static readonly GridCell[] Starts =
    {
        new(0, 0),
        new(SurveyLandscape.Width - 1, SurveyLandscape.Height - 1)
    };

    [Export]
    public AllocationStrategy Strategy { get; set; } =
        AllocationStrategy.ObstacleTreeWalk;

    [Export(PropertyHint.Range, "2,24,0.5")]
    public float SensorRadius { get; set; } = 9f;

    [Export(PropertyHint.Range, "5,150,1")]
    public float FlightSpeed { get; set; } = 48f;

    private readonly SurveyLandscape landscape = new();
    private readonly byte[] observers =
        new byte[SurveyLandscape.TileColumns * SurveyLandscape.TileRows];

    private readonly Node3D[] drones = new Node3D[DroneCount];
    private readonly Vector2[] positions = new Vector2[DroneCount];
    private readonly List<Vector2>[] routes = new List<Vector2>[DroneCount];
    private readonly int[] nextWaypoint = new int[DroneCount];
    private readonly float[] distanceFlown = new float[DroneCount];

    private MultiMesh tiles = null!;
    private ShaderMaterial terrainMaterial = null!;
    private Camera3D camera = null!;
    private Label progress = null!;

    private int covered;
    private int shared;
    private double elapsed;
    private bool angled = true;
    private bool running;

    public override void _Ready()
    {
        camera = GetNode<Camera3D>("Camera3D");
        progress = GetNode<Label>("HUD/Progress");

        BuildTerrain();
        BuildLandmarks();
        FitCamera();
        GetViewport().SizeChanged += FitCamera;

        if (Strategy == AllocationStrategy.VoronoiPreview)
        {
            ShowVoronoiPreview();
            return;
        }

        try
        {
            GridCell[][] planned = PlanRoutes();
            var droneScene = GD.Load<PackedScene>("res://scenes/Drone.tscn");

            for (int i = 0; i < DroneCount; i++)
            {
                routes[i] = FlightWaypoints(planned[i]);
                positions[i] = routes[i][0];
                nextWaypoint[i] = 1;

                drones[i] = droneScene.Instantiate<Node3D>();
                drones[i].Name = $"Drone{i + 1}";
                AddChild(drones[i]);

                ScanSegment(i, positions[i], positions[i]);
                UpdateDrone(i);
            }

            running = true;
            UpdateProgress();
        }
        catch (Exception error) when (
            error is ArgumentException or InvalidOperationException)
        {
            progress.Text = $"Cannot start {Strategy}\n{error.Message}";
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!running)
            return;

        elapsed += delta;
        bool anyMoving = false;

        for (int i = 0; i < DroneCount; i++)
        {
            AdvanceDrone(i, FlightSpeed * (float)delta);
            UpdateDrone(i);
            anyMoving |= nextWaypoint[i] < routes[i].Count;
        }

        running = anyMoving;
        UpdateProgress();
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is InputEventKey
            { Pressed: true, Echo: false, Keycode: Key.V })
        {
            angled = !angled;
            FitCamera();
            GetViewport().SetInputAsHandled();
        }
    }

    private GridCell[][] PlanRoutes()
    {
        GridMap navigation = landscape.Navigation;

        if (Strategy == AllocationStrategy.ObstacleTreeWalk)
            return ObstacleCoveragePlanner.Plan(navigation, Starts);

        var open = new GridMap(navigation.Width, navigation.Height);

        GridCell[][] preferred = Strategy switch
        {
            AllocationStrategy.RowBands =>
                RowBandPlanner.Plan(open, DroneCount),

            AllocationStrategy.ContiguousSweep =>
                ContiguousSweepPlanner.Plan(open, DroneCount),

            AllocationStrategy.VoronoiTreeWalk =>
                VoronoiTreeWalkPlanner.Plan(open, Starts),

            _ => throw new ArgumentOutOfRangeException(nameof(Strategy))
        };

        return preferred.Select(ConnectTraversableTargets).ToArray();
    }

    private GridCell[] ConnectTraversableTargets(GridCell[] preferred)
    {
        GridMap map = landscape.Navigation;
        var route = new List<GridCell>();

        foreach (GridCell target in preferred)
        {
            if (!map.IsTraversable(target))
                continue;

            if (route.Count == 0)
            {
                route.Add(target);
                continue;
            }

            GridCell from = route[^1];

            if (from == target)
                continue;

            int distance = Math.Abs(from.Column - target.Column)
                + Math.Abs(from.Row - target.Row);

            if (distance == 1)
                route.Add(target);
            else
                AppendDetour(map, from, target, route);
        }

        if (route.Count == 0)
            throw new InvalidOperationException("A drone has no surveyable targets.");

        return route.ToArray();
    }

    private static void AppendDetour(
        GridMap map, GridCell from, GridCell target, List<GridCell> route)
    {
        var queue = new Queue<GridCell>();
        var parent = new Dictionary<GridCell, GridCell> { [from] = from };
        queue.Enqueue(from);

        while (queue.TryDequeue(out GridCell current))
        {
            if (current == target)
            {
                var path = new Stack<GridCell>();

                for (GridCell cell = target; cell != from; cell = parent[cell])
                    path.Push(cell);

                route.AddRange(path);
                return;
            }

            foreach (GridCell next in map.Neighbors(current))
            {
                if (parent.TryAdd(next, current))
                    queue.Enqueue(next);
            }
        }

        throw new InvalidOperationException($"No route from {from} to {target}.");
    }

    private static List<Vector2> FlightWaypoints(GridCell[] cells)
    {
        if (cells.Length == 0)
            throw new InvalidOperationException("The planner returned an empty route.");

        var points = new List<Vector2> { SurveyLandscape.CellCenter(cells[0]) };

        // Keep turns and reversals. A straight run becomes one flight segment.
        for (int i = 1; i < cells.Length - 1; i++)
        {
            GridCell previous = cells[i - 1];
            GridCell current = cells[i];
            GridCell next = cells[i + 1];

            bool sameDirection =
                current.Column - previous.Column == next.Column - current.Column &&
                current.Row - previous.Row == next.Row - current.Row;

            if (!sameDirection)
                points.Add(SurveyLandscape.CellCenter(current));
        }

        if (cells.Length > 1)
            points.Add(SurveyLandscape.CellCenter(cells[^1]));

        return points;
    }

    private void AdvanceDrone(int drone, float remaining)
    {
        List<Vector2> route = routes[drone];

        while (remaining > 0f && nextWaypoint[drone] < route.Count)
        {
            Vector2 from = positions[drone];
            Vector2 target = route[nextWaypoint[drone]];
            float distance = from.DistanceTo(target);
            float travel = Mathf.Min(remaining, distance);
            bool arrived = travel >= distance;
            Vector2 to = arrived ? target : from.MoveToward(target, travel);

            ScanSegment(drone, from, to);
            positions[drone] = to;
            distanceFlown[drone] += travel;
            remaining -= travel;

            if (arrived)
                nextWaypoint[drone]++;
        }
    }

    private void ScanSegment(int drone, Vector2 from, Vector2 to)
    {
        int minX = SurveyLandscape.TileColumn(Mathf.Min(from.X, to.X) - SensorRadius);
        int maxX = SurveyLandscape.TileColumn(Mathf.Max(from.X, to.X) + SensorRadius);
        int minY = SurveyLandscape.TileRow(Mathf.Min(from.Y, to.Y) - SensorRadius);
        int maxY = SurveyLandscape.TileRow(Mathf.Max(from.Y, to.Y) + SensorRadius);

        Vector2 segment = to - from;
        float lengthSquared = segment.LengthSquared();
        float radiusSquared = SensorRadius * SensorRadius;
        byte bit = (byte)(1 << drone);

        for (int row = minY; row <= maxY; row++)
        {
            for (int column = minX; column <= maxX; column++)
            {
                int index = row * SurveyLandscape.TileColumns + column;
                byte previous = observers[index];

                if ((previous & bit) != 0)
                    continue;

                GridCell cell = SurveyLandscape.ParentCell(column, row);
                if (landscape.GroundAt(cell) != SurveyGround.Open)
                    continue;

                Vector2 center = SurveyLandscape.TileCenter(column, row);
                float t = lengthSquared == 0f
                    ? 0f
                    : Mathf.Clamp((center - from).Dot(segment) / lengthSquared, 0f, 1f);

                if (center.DistanceSquaredTo(from + t * segment) > radiusSquared)
                    continue;

                observers[index] = (byte)(previous | bit);

                if (previous == 0)
                    covered++;
                else
                    shared++;

                tiles.SetInstanceColor(index, previous == 0
                    ? DroneColors[drone].Darkened(0.32f)
                    : new Color("#b297d8"));
            }
        }
    }

    private void UpdateDrone(int drone)
    {
        Vector2 point = positions[drone];
        drones[drone].Position = new Vector3(point.X, FlightAltitude, point.Y);

        if (nextWaypoint[drone] < routes[drone].Count)
        {
            Vector2 heading = routes[drone][nextWaypoint[drone]] - point;
            drones[drone].Rotation = new Vector3(
                0f, Mathf.Atan2(-heading.X, -heading.Y), 0f);
        }

        terrainMaterial.SetShaderParameter(
            drone == 0 ? "drone_one" : "drone_two", point);
    }

    private void BuildTerrain()
    {
        terrainMaterial = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://shaders/survey_terrain.gdshader")
        };
        terrainMaterial.SetShaderParameter("sensor_radius", SensorRadius);

        // Keep the footprint outside the field until a drone is placed.
        var outside = new Vector2(10000f, 10000f);
        terrainMaterial.SetShaderParameter("drone_one", outside);
        terrainMaterial.SetShaderParameter("drone_two", outside);

        tiles = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new BoxMesh { Size = Vector3.One, Material = terrainMaterial },
            InstanceCount = observers.Length
        };

        for (int row = 0; row < SurveyLandscape.TileRows; row++)
        {
            for (int column = 0; column < SurveyLandscape.TileColumns; column++)
            {
                int index = row * SurveyLandscape.TileColumns + column;
                GridCell cell = SurveyLandscape.ParentCell(column, row);
                Vector2 point = SurveyLandscape.TileCenter(column, row);
                float top = landscape.SurfaceHeight(point, cell);
                float height = top - TerrainBottom;

                var basis = Basis.Identity.Scaled(new Vector3(
                    SurveyLandscape.TileSize, height, SurveyLandscape.TileSize));

                tiles.SetInstanceTransform(index, new Transform3D(
                    basis, new Vector3(point.X, TerrainBottom + height / 2f, point.Y)));

                Color color = landscape.GroundAt(cell) switch
                {
                    SurveyGround.Mountain when top > 28f => new Color("#c1c3b6"),
                    SurveyGround.Mountain => new Color("#867d71"),
                    SurveyGround.Gorge => new Color("#485e68"),
                    SurveyGround.Woodland => new Color("#496a46"),
                    SurveyGround.Building => new Color("#77776d"),
                    _ => new Color("#718768")
                };

                tiles.SetInstanceColor(index, color);
            }
        }

        AddChild(new MultiMeshInstance3D
        {
            Name = "SurveyTerrain",
            Multimesh = tiles,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private void BuildLandmarks()
    {
        var trunk = new CylinderMesh
        {
            TopRadius = 0.5f,
            BottomRadius = 0.8f,
            Height = 5f,
            RadialSegments = 7,
            Material = Material("#755438")
        };

        var canopy = new CylinderMesh
        {
            TopRadius = 0f,
            BottomRadius = 3.4f,
            Height = 8f,
            RadialSegments = 8,
            Material = Material("#365d41")
        };

        for (int row = 0; row < SurveyLandscape.Height; row++)
        {
            for (int column = 0; column < SurveyLandscape.Width; column++)
            {
                var cell = new GridCell(column, row);
                if (landscape.GroundAt(cell) != SurveyGround.Woodland)
                    continue;

                Vector2 point = SurveyLandscape.CellCenter(cell);
                float y = landscape.SurfaceHeight(point, cell);

                AddMesh(trunk, new Vector3(point.X, y + 2.5f, point.Y));
                AddMesh(canopy, new Vector3(point.X, y + 7f, point.Y));
            }
        }

        // Each rectangular group of building cells becomes one building.
        for (int row = 0; row < SurveyLandscape.Height; row++)
        {
            for (int column = 0; column < SurveyLandscape.Width; column++)
            {
                if (!IsBuilding(column, row) ||
                    IsBuilding(column - 1, row) || IsBuilding(column, row - 1))
                    continue;

                int width = 1;
                int depth = 1;
                while (IsBuilding(column + width, row))
                    width++;
                while (IsBuilding(column, row + depth))
                    depth++;

                AddBuilding(column, row, width, depth);
            }
        }
    }

    private bool IsBuilding(int column, int row)
    {
        var cell = new GridCell(column, row);
        return landscape.Navigation.Contains(cell) &&
            landscape.GroundAt(cell) == SurveyGround.Building;
    }

    private void AddBuilding(int column, int row, int width, int depth)
    {
        var cell = new GridCell(column, row);
        Vector2 first = SurveyLandscape.CellCenter(cell);
        float size = SurveyLandscape.CellSize;
        float x = first.X + (width - 1) * size / 2f;
        float z = first.Y + (depth - 1) * size / 2f;
        float baseY = landscape.SurfaceHeight(first, cell);
        float height = 9f + (column % 3) * 2f;

        var walls = new BoxMesh
        {
            Size = new Vector3(width * size - 3f, height, depth * size - 3f),
            Material = Material("#b6a38b")
        };
        var roof = new BoxMesh
        {
            Size = new Vector3(width * size - 1.5f, 1.2f, depth * size - 1.5f),
            Material = Material("#705b54")
        };

        AddMesh(walls, new Vector3(x, baseY + height / 2f, z));
        AddMesh(roof, new Vector3(x, baseY + height + 0.6f, z));
    }

    private static StandardMaterial3D Material(string hex) =>
        new() { AlbedoColor = new Color(hex), Roughness = 1f };

    private void AddMesh(Mesh mesh, Vector3 position) =>
        AddChild(new MeshInstance3D { Mesh = mesh, Position = position });

    private void ShowVoronoiPreview()
    {
        var open = new GridMap(SurveyLandscape.Width, SurveyLandscape.Height);
        int[,] owners = VoronoiPartition.AssignOwners(open, Starts);

        for (int row = 0; row < SurveyLandscape.TileRows; row++)
        {
            for (int column = 0; column < SurveyLandscape.TileColumns; column++)
            {
                GridCell cell = SurveyLandscape.ParentCell(column, row);
                if (landscape.GroundAt(cell) != SurveyGround.Open)
                    continue;

                int owner = owners[cell.Column, cell.Row];
                tiles.SetInstanceColor(
                    row * SurveyLandscape.TileColumns + column,
                    DroneColors[owner].Darkened(0.32f));
            }
        }

        progress.Text =
            "Euclidean Voronoi allocation preview\n" +
            "Teal   Drone1     Gold   Drone2\n" +
            "V   Toggle view";
    }

    private void FitCamera()
    {
        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        if (viewport.X <= 0f || viewport.Y <= 0f)
            return;

        var focus = new Vector3(0f, 14f, 0f);
        Vector3 direction = angled
            ? new Vector3(0.32f, 1.15f, 0.85f).Normalized()
            : Vector3.Up;

        camera.Position = focus + direction * 800f;
        camera.LookAt(ToGlobal(focus), angled ? Vector3.Up : Vector3.Forward);
        camera.Projection = Camera3D.ProjectionType.Orthogonal;
        camera.KeepAspect = Camera3D.KeepAspectEnum.Height;
        camera.Far = 1600f;

        var bounds = new Vector3(
            SurveyLandscape.WorldWidth + 8f, 58f, SurveyLandscape.WorldDepth + 8f);
        float width = camera.Basis.X.Abs().Dot(bounds);
        float height = camera.Basis.Y.Abs().Dot(bounds);

        camera.Size = 1.05f * Mathf.Max(height, width * viewport.Y / viewport.X);
    }

    private void UpdateProgress()
    {
        string state = running ? "Flying" : "Routes complete";
        int target = landscape.SurveyableTiles;

        progress.Text =
            $"{Strategy}    {state}    {elapsed:F1} s\n" +
            $"Observed ground   {covered:N0} / {target:N0} " +
            $"({100.0 * covered / target:F1}%)\n" +
            $"Seen by both   {shared:N0} tiles\n" +
            $"Distance   Drone1 {distanceFlown[0]:N0}    " +
            $"Drone2 {distanceFlown[1]:N0}\n" +
            "V   Toggle view";
    }
}
