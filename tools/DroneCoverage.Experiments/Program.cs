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
    "full_coverage_tick,finish_tick,total_moves");

foreach (var planner in planners)
{
    const int droneCount = 3;
    const int failedDrone = 2;
    var routes = planner.Plan(droneCount);

    WriteTrial(output, planner.Name, routes, 0, null, false);

    foreach (int failureTick in new[] { 0, 10, 20 })
    {
        WriteTrial(output, planner.Name, routes, failedDrone, failureTick, false);
        WriteTrial(output, planner.Name, routes, failedDrone, failureTick, true);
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

WriteTrial(output, "VoronoiTreeWalk", VoronoiTreeWalkPlanner.Plan(starts),
    0, null, false);

// A fleet with no survivor provides a useful recovery edge case.
WriteTrial(output, "ContiguousSweep", ContiguousSweepPlanner.Plan(1),
    1, 0, true);

Console.WriteLine($"Wrote 16 scenarios to {Path.GetFullPath(outputPath)}");

static void WriteTrial(
    TextWriter output,
    string strategy,
    GridCell[][] routes,
    int failedDrone,
    int? failureTick,
    bool recoveryEnabled)
{
    var sim = new FleetSimulation(routes);
    int? recoveryStartTick = null;
    int? coveredAtRecoveryStart = null;
    bool failureApplied = false;

    while (true)
    {
        // Tick zero is initial placement. At later ticks, the move for
        // that tick has already happened, matching the Godot controller.
        if (!failureApplied && failureTick == sim.Tick)
        {
            sim.FailDrone(failedDrone - 1);
            failureApplied = true;
        }

        if (sim.IsFinished)
        {
            if (!recoveryEnabled || !sim.TryAssignRecovery())
                break;

            recoveryStartTick = sim.Tick;
            coveredAtRecoveryStart = sim.CoveredCells;
        }

        sim.Advance();
    }

    if (failureTick.HasValue && !failureApplied)
        throw new InvalidOperationException("The run ended before the scheduled failure.");

    output.WriteLine(string.Join(",",
        strategy,
        Number(routes.Length),
        Number(failedDrone),
        Number(failureTick),
        recoveryEnabled ? "true" : "false",
        Number(recoveryStartTick),
        Number(coveredAtRecoveryStart),
        Number(sim.CoveredCells),
        Number(sim.FullCoverageTick),
        Number(sim.Tick),
        Number(sim.TotalMoves)));
}

static string Number(int? value) =>
    value?.ToString(CultureInfo.InvariantCulture) ?? "";
