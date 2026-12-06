#nullable enable

using DroneCoverage.Core;
using Godot;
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

public partial class SimulationController : Node3D
{
    [Export(PropertyHint.Range, "1,64,1")]
    public int MapWidth { get; set; } = GridMap.DefaultSide;

    [Export(PropertyHint.Range, "1,64,1")]
    public int MapHeight { get; set; } = GridMap.DefaultSide;

    [Export]
    public FieldLayout MapLayout { get; set; } = FieldLayout.Open;

    [Export]
    public int MapSeed { get; set; } = 42;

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

    [Export]
    public int[] FailedDroneNumbers { get; set; } = System.Array.Empty<int>();

    [Export]
    public int[] FailureTicks { get; set; } = System.Array.Empty<int>();

    protected ScenarioRun CreateRun(GridMap map, GridCell[][] routes)
    {
        var numbers = FailedDroneNumbers;
        if (numbers.Length == 0 && FailedDroneNumber != 0)
            numbers = new[] { FailedDroneNumber };
        if (FailureTicks.Length != 0 && FailureTicks.Length != numbers.Length)
            throw new System.ArgumentException("Provide one failure tick per selected drone.");
        var schedule = numbers.Select((number, i) =>
            new DroneFailure(number, FailureTicks.Length == 0 ? FailureTick : FailureTicks[i])).ToArray();
        return new ScenarioRun(map, routes, schedule, EnableRecovery);
    }

    protected string FailureMessage(ScenarioRun scenario)
    {
        var events = scenario.Failures.Where(f => scenario.Fleet.IsFailed(f.DroneNumber - 1) || scenario.FailureMissed);
        return string.Join(", ", events.Select(f => scenario.Fleet.IsFailed(f.DroneNumber - 1)
            ? $"Drone {f.DroneNumber} failed at tick {f.Tick}"
            : $"Drone {f.DroneNumber} missed tick {f.Tick} (run ended)"));
    }

    [Export(PropertyHint.Range, "0,200,1")]
    public int FailureTick { get; set; } = 10;

    [Export]
    public bool EnableRecovery { get; set; }

    private CoverageFieldView? fieldView;
    private Node3D[] drones = null!;
    private StandardMaterial3D[] trails = null!;
    private Label progress = null!;
    private Godot.Timer stepTimer = null!;
    private ScenarioRun run = null!;
    private string fieldDescription = "";

    public override void _Ready()
    {
        progress = GetNode<Label>("Progress");
        stepTimer = GetNode<Godot.Timer>("StepTimer");

        try
        {
            var starts = VoronoiStarts
                .Select(point => new GridCell(point.X, point.Y))
                .ToArray();

            var field = BuildField(starts);
            fieldView = new CoverageFieldView { Name = "FieldView" };
            AddChild(fieldView);
            fieldView.Build(
                field.Map,
                field.Trees,
                GetNode<MeshInstance3D>("Ground"),
                GetNode<Camera3D>("Camera3D"),
                StartAngled);

            if (Strategy == AllocationStrategy.VoronoiPreview)
            {
                ShowVoronoiPreview(field.Map, starts);
                return;
            }

            var routes = Strategy switch
            {
                AllocationStrategy.RowBands =>
                    RowBandPlanner.Plan(field.Map, DroneCount),
                AllocationStrategy.ContiguousSweep =>
                    ContiguousSweepPlanner.Plan(field.Map, DroneCount),
                AllocationStrategy.VoronoiTreeWalk =>
                    VoronoiTreeWalkPlanner.Plan(field.Map, starts),
                AllocationStrategy.ObstacleTreeWalk =>
                    ObstacleCoveragePlanner.Plan(field.Map, starts),
                _ => throw new System.ArgumentOutOfRangeException(nameof(Strategy))
            };

            run = CreateRun(field.Map, routes);

            CreateFleet(run.Fleet.DroneCount);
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

        if (!run.Fleet.IsFinished)
            stepTimer.Start();
    }

    private GeneratedField BuildField(GridCell[] starts)
    {
        if (MapLayout is FieldLayout.SeededPassage or FieldLayout.SeededWoodland)
        {
            fieldDescription = $"{MapLayout} · seed {MapSeed} · v{ScenarioMap.GeneratorVersion}";
            return ScenarioMap.Generate(MapWidth, MapHeight, MapLayout, MapSeed, starts);
        }

        var trees = TreeCells
            .Select(point => new GridCell(point.X, point.Y))
            .ToHashSet();

        return new GeneratedField(
            ScenarioMap.Create(MapWidth, MapHeight, MapLayout, trees),
            trees);
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false, Keycode: Key.V })
        {
            fieldView?.ToggleCamera();
            GetViewport().SetInputAsHandled();
        }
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
        run.Advance();
        UpdateRun();
    }

    private void UpdateRun()
    {
        var simulation = run.Fleet;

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

        if (fieldDescription.Length > 0)
            progress.Text += $"\n{fieldDescription}";

        if (simulation.FullCoverageTick is int tick)
            progress.Text += $"\nFull coverage at tick {tick}";

        if (run.FailureApplied || run.FailureMissed)
            progress.Text += "\n" + FailureMessage(run);

        if (run.RecoveryStartTick is int recoveryTick)
            progress.Text += $"\nRecovery assigned at tick {recoveryTick}";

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
