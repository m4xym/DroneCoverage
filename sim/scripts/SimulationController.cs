#nullable enable

using DroneCoverage.Core;
using Godot;
using System.Collections.Generic;
using System.Linq;

using GridMap = DroneCoverage.Core.GridMap;

public enum AllocationStrategy
{
    RowBands = 0,
    ContiguousSweep = 1,
    VoronoiPreview = 2,
    VoronoiTreeWalk = 3,
    ObstacleTreeWalk = 4
}

public enum FieldLayout
{
    Open = 0,
    WallWithGap = 1
}

public partial class SimulationController : Node3D
{
    [Export(PropertyHint.Range, "1,64,1")]
    public int MapWidth { get; set; } = GridMap.DefaultSide;

    [Export(PropertyHint.Range, "1,64,1")]
    public int MapHeight { get; set; } = GridMap.DefaultSide;

    [Export]
    public FieldLayout MapLayout { get; set; } = FieldLayout.Open;

    [Export]
    public Godot.Collections.Array<Vector2I> TreeCells { get; set; } = new();

    [Export]
    public bool StartAngled { get; set; }

    [Export(PropertyHint.Range, "1,64,1")]
    public int DroneCount { get; set; } = 2;

    [Export]
    public AllocationStrategy Strategy { get; set; } = AllocationStrategy.RowBands;

    [Export]
    public Godot.Collections.Array<Vector2I> VoronoiStarts { get; set; } = new()
    {
        new Vector2I(0, 0),
        new Vector2I(9, 0),
        new Vector2I(0, 9)
    };

    [Export(PropertyHint.Range, "0,100,1")]
    public int FailedDroneNumber { get; set; }

    [Export(PropertyHint.Range, "0,200,1")]
    public int FailureTick { get; set; } = 10;

    [Export]
    public bool EnableRecovery { get; set; }

    private CoverageFieldView? fieldView;
    private Node3D[] drones = null!;
    private StandardMaterial3D[] trails = null!;
    private Label progress = null!;
    private Godot.Timer stepTimer = null!;
    private FleetSimulation simulation = null!;
    private string runStatus = "";

    public override void _Ready()
    {
        progress = GetNode<Label>("Progress");
        stepTimer = GetNode<Godot.Timer>("StepTimer");

        try
        {
            var trees = TreeCells
                .Select(point => new GridCell(point.X, point.Y))
                .ToHashSet();

            var map = CreateMap(trees);

            fieldView = new CoverageFieldView { Name = "FieldView" };
            AddChild(fieldView);
            fieldView.Build(
                map, trees,
                GetNode<MeshInstance3D>("Ground"),
                GetNode<Camera3D>("Camera3D"),
                StartAngled);

            var starts = VoronoiStarts
                .Select(point => new GridCell(point.X, point.Y))
                .ToArray();

            if (Strategy == AllocationStrategy.VoronoiPreview)
            {
                ShowVoronoiPreview(map, starts);
                return;
            }

            var routes = Strategy switch
            {
                AllocationStrategy.RowBands =>
                    RowBandPlanner.Plan(map, DroneCount),
                AllocationStrategy.ContiguousSweep =>
                    ContiguousSweepPlanner.Plan(map, DroneCount),
                AllocationStrategy.VoronoiTreeWalk =>
                    VoronoiTreeWalkPlanner.Plan(map, starts),
                AllocationStrategy.ObstacleTreeWalk =>
                    ObstacleCoveragePlanner.Plan(map, starts),
                _ => throw new System.ArgumentOutOfRangeException(nameof(Strategy))
            };

            if (FailedDroneNumber < 0 || FailedDroneNumber > routes.Length)
            {
                throw new System.ArgumentException(
                    $"Choose a failed drone from 1 to {routes.Length}, or 0 for none.");
            }

            simulation = new FleetSimulation(map, routes);
            CreateFleet(simulation.DroneCount);
        }
        catch (System.Exception error) when (
            error is System.ArgumentException or System.InvalidOperationException)
        {
            GetNode<Node3D>("Drone1").Hide();
            progress.Text = $"Cannot start scenario\n{error.Message}";
            return;
        }

        stepTimer.Timeout += AdvanceFleet;
        UpdateRun();

        if (!simulation.IsFinished)
            stepTimer.Start();
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false, Keycode: Key.V })
        {
            fieldView?.ToggleCamera();
            GetViewport().SetInputAsHandled();
        }
    }

    private GridMap CreateMap(HashSet<GridCell> trees)
    {
        var blocked = new HashSet<GridCell>(trees);

        if (MapLayout == FieldLayout.WallWithGap)
        {
            if (MapWidth < 3 || MapHeight < 2)
            {
                throw new System.ArgumentException(
                    "The wall-with-gap layout requires at least 3 columns and 2 rows.");
            }

            int wallColumn = (MapWidth - 1) / 2;
            int gapRow = 2 * MapHeight / 3;

            for (int row = 0; row < MapHeight; row++)
            {
                var cell = new GridCell(wallColumn, row);

                if (trees.Contains(cell))
                {
                    throw new System.ArgumentException(
                        $"Tree {cell} overlaps the wall or its passage. " +
                        "Place it on either side of the wall.");
                }

                if (row != gapRow)
                    blocked.Add(cell);
            }
        }

        return new GridMap(MapWidth, MapHeight, blocked);
    }

    private static Color TrailColor(int index) => index switch
    {
        0 => Colors.LightSeaGreen,
        1 => Colors.Goldenrod,
        _ => Color.FromHsv((0.65f + (index - 2) * 0.618034f) % 1f, 0.7f, 0.9f)
    };

    private void CreateFleet(int count)
    {
        drones = new Node3D[count];
        trails = new StandardMaterial3D[count];

        var firstDrone = GetNode<Node3D>("Drone1");
        drones[0] = firstDrone;

        for (int i = 1; i < count; i++)
        {
            var drone = (Node3D)firstDrone.Duplicate();
            drone.Name = $"Drone{i + 1}";
            AddChild(drone);
            drones[i] = drone;
        }

        for (int i = 0; i < count; i++)
            trails[i] = new StandardMaterial3D { AlbedoColor = TrailColor(i) };
    }

    private void AdvanceFleet()
    {
        simulation.Advance();
        UpdateRun();
    }

    private void UpdateRun()
    {
        if (FailedDroneNumber > 0 && simulation.Tick == FailureTick)
        {
            simulation.FailDrone(FailedDroneNumber - 1);
            runStatus = $"Drone{FailedDroneNumber} stopped at tick {simulation.Tick}";
        }

        if (simulation.IsFinished && EnableRecovery && simulation.TryAssignRecovery())
            runStatus += $"\nRecovery assigned at tick {simulation.Tick}";

        for (int i = 0; i < simulation.DroneCount; i++)
        {
            var cell = simulation.Position(i);
            fieldView!.ColorTile(cell, trails[i]);
            drones[i].Position = fieldView.DronePosition(cell);
        }

        progress.Text =
            $"Visited {simulation.CoveredCells} / {simulation.TargetCellCount}\n" +
            $"Movement ticks: {simulation.Tick}\n" +
            $"Fleet moves: {simulation.TotalMoves}";

        if (simulation.FullCoverageTick is int tick)
            progress.Text += $"\nFull coverage at tick {tick}";

        if (runStatus.Length > 0)
            progress.Text += $"\n{runStatus}";

        if (simulation.IsFinished)
        {
            stepTimer.Stop();

            if (simulation.CoveredCells < simulation.TargetCellCount)
                progress.Text += "\nRun ended with incomplete coverage.";
        }
    }

    private void ShowVoronoiPreview(GridMap map, GridCell[] starts)
    {
        var owners = VoronoiPartition.AssignOwners(map, starts);
        CreateFleet(starts.Length);

        var counts = new int[starts.Length];

        foreach (var cell in map.TraversableCells())
        {
            int owner = owners[cell.Column, cell.Row];
            fieldView!.ColorTile(cell, trails[owner]);
            counts[owner]++;
        }

        for (int i = 0; i < starts.Length; i++)
            drones[i].Position = fieldView!.DronePosition(starts[i]);

        var lines = counts.Select((count, i) => $"Drone{i + 1}: {count} cells");
        progress.Text = "Assigned territory\n" + string.Join("\n", lines);
    }
}
