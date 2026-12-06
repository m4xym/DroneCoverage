using System.Globalization;
using DroneCoverage.Core;

string fileName = args.Length switch
{
    0 => "coverage-results.csv",
    1 => args[0],
    _ => throw new ArgumentException("Usage: DroneCoverage.Experiments [filename.csv]")
};

if (Path.GetFileName(fileName) != fileName ||
    !fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
{
    throw new ArgumentException("Provide a CSV filename such as run-02.csv.");
}

string outputDir = Path.Combine("artifacts", "experiments");
Directory.CreateDirectory(outputDir);
string outputPath = Path.Combine(outputDir, fileName);

var planners = new (string Name, Func<int, GridCell[][]> Plan)[]
{
    ("RowBands", RowBandPlanner.Plan),
    ("ContiguousSweep", ContiguousSweepPlanner.Plan)
};

using var output = new StreamWriter(outputPath);
output.WriteLine(
    "strategy,drone_count,failed_drone,failure_tick,recovery_enabled," +
    "recovery_start_tick,covered_at_recovery_start,covered_cells," +
    "full_coverage_tick,finish_tick,total_moves,target_cells,failure_applied");

foreach (var planner in planners)
{
    const int droneCount = 3;
    const int failedDrone = 2;
    var routes = planner.Plan(droneCount);

    WriteTrial(output, GridMap.Default, planner.Name, routes, 0, null, false);

    foreach (int failureTick in new[] { 0, 10, 20 })
    {
        WriteTrial(output, GridMap.Default, planner.Name, routes, failedDrone, failureTick, false);
        WriteTrial(output, GridMap.Default, planner.Name, routes, failedDrone, failureTick, true);
    }
}

// Include the closed tree walk as a separate baseline. Its drones start
// at specified corners and return home after covering their territories.
var starts = new[]
{
    new GridCell(0, 0),
    new GridCell(9, 0),
    new GridCell(0, 9)
};

WriteTrial(output, GridMap.Default, "VoronoiTreeWalk", VoronoiTreeWalkPlanner.Plan(starts),
    0, null, false);

// A fleet with no survivor provides a useful recovery edge case.
WriteTrial(output, GridMap.Default, "ContiguousSweep", ContiguousSweepPlanner.Plan(1),
    1, 0, true);

var grove = ScenarioMap.Create(20, 12, FieldLayout.WallWithGap,
    new HashSet<GridCell> { new(13, 3), new(14, 3), new(14, 4) });
var groveRoutes = ObstacleCoveragePlanner.Plan(grove, new GridCell[] { new(0, 0), new(19, 0) });
WriteTrial(output, grove, "ObstacleTreeWalk", groveRoutes, 2, 10, true);

Console.WriteLine($"Wrote 17 scenarios to {Path.GetFullPath(outputPath)}");

static void WriteTrial(
    TextWriter output,
    GridMap map,
    string strategy,
    GridCell[][] routes,
    int failedDrone,
    int? failureTick,
    bool recoveryEnabled)
{
    var run = new ScenarioRun(map, routes, failedDrone, failureTick, recoveryEnabled);
    while (run.Advance()) { }
    var sim = run.Fleet;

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
        run.FailureApplied ? "true" : "false"));
}

static string Number(int? value) =>
    value?.ToString(CultureInfo.InvariantCulture) ?? "";
