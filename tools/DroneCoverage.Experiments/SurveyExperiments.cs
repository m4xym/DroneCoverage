using System.Globalization;
using DroneCoverage.Core;

internal static class SurveyExperiments
{
    private const int Width = 20, Height = 13;
    private const float Radius = 9, Speed = 48;
    private const float StepSeconds = SurveyObservations.CellSize / Speed;
    private static readonly GridCell[] Starts = [new(0, 0), new(19, 0)];

    public static void Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        string directory = Path.Combine("artifacts", "experiments", "survey");
        Directory.CreateDirectory(directory);
        using var runs = File.CreateText(Path.Combine(directory, "runs.csv"));
        using var traces = File.CreateText(Path.Combine(directory, "coverage.csv"));
        runs.WriteLine("run,planner,layout,seed,width,height,generator_version,drone_count,starts,radius,speed,step_seconds,failed_drone,failure_tick,recovery,failure_applied,eligible_tiles,observed_tiles,shared_tiles,coverage_pct,overlap_pct,status_95,time_95_s,finish_s,distance");
        traces.WriteLine("run,time_s,coverage_pct");
        int id = 0;
        var open = new GridMap(Width, Height);
        foreach (var layout in new[] { FieldLayout.SeededPassage, FieldLayout.SeededWoodland })
        foreach (int seed in new[] { 42, 137, 2026, 9001 })
        {
            var field = ScenarioMap.Generate(Width, Height, layout, seed, Starts);
            var map = field.Map;
            var routesByPlanner = new (string Name, GridCell[][] Routes)[]
            {
                ("RowBands", RowBandPlanner.Plan(open, Starts.Length).Select(map.ConnectRoute).ToArray()),
                ("ContiguousSweep", ContiguousSweepPlanner.Plan(open, Starts.Length).Select(map.ConnectRoute).ToArray()),
                ("VoronoiTreeWalk", VoronoiTreeWalkPlanner.Plan(open, Starts).Select(map.ConnectRoute).ToArray()),
                ("ObstacleTreeWalk", ObstacleCoveragePlanner.Plan(map, Starts))
            };
            foreach (var (name, routes) in routesByPlanner)
            foreach (var (failed, tick, recovery) in new (int, int?, bool)[] { (0, null, false), (2, 10, false), (2, 10, true) })
            {
                id++;
                var run = new ScenarioRun(map, routes, failed, tick, recovery);
                var fleet = run.Fleet;
                var survey = new SurveyObservations(map, new SurveyGround[Width, Height]);
                var previous = routes.Select(r => r[0]).ToArray();
                float? threshold = null;
                double coverage;
                do
                {
                    for (int i = 0; i < routes.Length; i++)
                    {
                        var p = previous[i];
                        var q = fleet.Position(i);
                        if (fleet.Tick == 0 || p != q)
                            survey.Scan(i, X(p), Y(p), X(q), Y(q), Radius);
                        previous[i] = q;
                    }
                    coverage = 100.0 * survey.Observed / survey.Eligible;
                    float seconds = fleet.Tick * StepSeconds;
                    if (coverage >= 95)
                        threshold ??= seconds;
                    traces.WriteLine($"{id},{seconds},{coverage:F6}");
                } while (run.Advance());

                string starts = string.Join("|", routes.Select(r => $"{r[0].Column}:{r[0].Row}"));
                double overlap = 100.0 * survey.Shared / survey.Eligible;
                string status = threshold.HasValue ? "reached" : "missed";
                runs.WriteLine($"{id},{name},{layout},{seed},{Width},{Height},{ScenarioMap.GeneratorVersion},{routes.Length},{starts},{Radius},{Speed},{StepSeconds},{failed},{tick},{recovery},{run.FailureApplied},{survey.Eligible},{survey.Observed},{survey.Shared},{coverage:F6},{overlap:F6},{status},{threshold},{fleet.Tick * StepSeconds},{fleet.TotalMoves * SurveyObservations.CellSize}");
            }
        }
        Console.WriteLine($"Wrote {id} matched survey runs to {directory}");
    }

    private static float X(GridCell cell) => (cell.Column + 0.5f - Width / 2f) * SurveyObservations.CellSize;
    private static float Y(GridCell cell) => (cell.Row + 0.5f - Height / 2f) * SurveyObservations.CellSize;
}
