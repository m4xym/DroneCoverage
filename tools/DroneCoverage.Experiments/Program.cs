using System.Globalization;
using DroneCoverage.Core;

if (args is ["--survey", "--seed", var seedText] && int.TryParse(seedText, out int experimentSeed))
{
    SurveyExperiments.Run(experimentSeed);
    return;
}

if (args is ["--survey"])
{
    SurveyExperiments.Run();
    return;
}

string fileName = args.Length switch
{
    0 => "coverage-results.csv",
    1 => args[0],
    _ => throw new ArgumentException("Usage: DroneCoverage.Experiments [filename.csv]")
};

if (Path.GetFileName(fileName) != fileName ||
    !fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
{
    throw new ArgumentException("Provide a CSV filename such as step-42.csv.");
}

string outputDir = Path.Combine("artifacts", "experiments");
Directory.CreateDirectory(outputDir);
string outputPath = Path.Combine(outputDir, fileName);

using var output = new StreamWriter(outputPath);
output.WriteLine(
    "strategy,drone_count,failed_drone,failure_tick,recovery_enabled," +
    "recovery_start_tick,covered_at_recovery_start,covered_cells," +
    "full_coverage_tick,finish_tick,total_moves,target_cells,failure_applied," +
    "layout,width,height,seed,generator_version,blocked_cells,obstacle_density,starts");

int trials = 0;

var planners = new (string Name, Func<int, GridCell[][]> Plan)[]
{
    ("RowBands", RowBandPlanner.Plan),
    ("ContiguousSweep", ContiguousSweepPlanner.Plan)
};

foreach (var planner in planners)
{
    var routes = planner.Plan(3);
    WriteTrial(GridMap.Default, FieldLayout.Open, null, planner.Name, routes, 0, null, false);

    foreach (int tick in new[] { 0, 10, 20 })
    {
        WriteTrial(GridMap.Default, FieldLayout.Open, null, planner.Name, routes, 2, tick, false);
        WriteTrial(GridMap.Default, FieldLayout.Open, null, planner.Name, routes, 2, tick, true);
    }
}

var cornerStarts = new[]
{
    new GridCell(0, 0), new GridCell(9, 0), new GridCell(0, 9)
};

WriteTrial(GridMap.Default, FieldLayout.Open, null, "VoronoiTreeWalk",
    VoronoiTreeWalkPlanner.Plan(cornerStarts), 0, null, false);

WriteTrial(GridMap.Default, FieldLayout.Open, null, "ContiguousSweep",
    ContiguousSweepPlanner.Plan(1), 1, 0, true);

const int width = 20;
const int height = 12;
var starts = new[] { new GridCell(0, 0), new GridCell(19, 0) };

var grove = ScenarioMap.Create(width, height, FieldLayout.WallWithGap,
    new HashSet<GridCell> { new(13, 3), new(14, 3), new(14, 4) });

WriteTrial(grove, FieldLayout.WallWithGap, null, "ObstacleTreeWalk",
    ObstacleCoveragePlanner.Plan(grove, starts), 2, 10, true);

WriteMatchedTrials(new GridMap(width, height), FieldLayout.Open, null);

foreach (var layout in new[] { FieldLayout.SeededPassage, FieldLayout.SeededWoodland })
{
    foreach (int seed in new[] { 42, 137, 2026, 9001 })
    {
        var field = ScenarioMap.Generate(width, height, layout, seed, starts);
        WriteMatchedTrials(field.Map, layout, seed);
    }
}

Console.WriteLine($"Wrote {trials} scenarios to {Path.GetFullPath(outputPath)}");

void WriteMatchedTrials(GridMap map, FieldLayout layout, int? seed)
{
    var routes = ObstacleCoveragePlanner.Plan(map, starts);

    WriteTrial(map, layout, seed, "ObstacleTreeWalk", routes, 0, null, false);
    WriteTrial(map, layout, seed, "ObstacleTreeWalk", routes, 2, 10, false);
    WriteTrial(map, layout, seed, "ObstacleTreeWalk", routes, 2, 10, true);
}

void WriteTrial(
    GridMap map,
    FieldLayout layout,
    int? seed,
    string strategy,
    GridCell[][] routes,
    int failedDrone,
    int? failureTick,
    bool recoveryEnabled)
{
    var run = new ScenarioRun(map, routes, failedDrone, failureTick, recoveryEnabled);

    while (run.Advance()) { }

    var sim = run.Fleet;
    int area = checked(map.Width * map.Height);
    int blocked = area - map.TraversableCellCount;
    string density = ((double)blocked / area).ToString("F6", CultureInfo.InvariantCulture);
    string startCells = string.Join("|", routes.Select(route =>
        FormattableString.Invariant($"{route[0].Column}:{route[0].Row}")));

    output.WriteLine(string.Join(",",
        strategy,
        Number(routes.Length),
        Number(failedDrone),
        Number(failureTick),
        recoveryEnabled ? "true" : "false",
        Number(run.RecoveryStartTick),
        Number(run.CoveredAtRecoveryStart),
        Number(sim.CoveredCells),
        Number(sim.FullCoverageTick),
        Number(sim.Tick),
        Number(sim.TotalMoves),
        Number(sim.TargetCellCount),
        run.FailureApplied ? "true" : "false",
        layout.ToString(),
        Number(map.Width),
        Number(map.Height),
        Number(seed),
        Number(seed.HasValue ? ScenarioMap.GeneratorVersion : null),
        Number(blocked),
        density,
        startCells));

    trials++;
}

static string Number(int? value) =>
    value?.ToString(CultureInfo.InvariantCulture) ?? "";
