using System.Globalization;
using System.Text.Json;
using DroneCoverage.Core;

internal static class SurveyExperiments
{
    private const int Width = 20, Height = 13;
    private const int FleetSize = 4, FailureCount = 2, DrawsPerMap = 5;
    private const float Radius = 9, Speed = 48;
    private const float StepSeconds = SurveyObservations.CellSize / Speed;

    public static void Run(int experimentSeed = 2026)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        string directory = Path.Combine("artifacts", "experiments", "survey-randomized");
        Directory.CreateDirectory(directory);
        string runPath = Path.Combine(directory, "runs.csv");
        string tracePath = Path.Combine(directory, "coverage.csv");
        var scenarios = new List<object>();
        int runId = 0;
        using (var runs = File.CreateText(runPath))
        using (var traces = File.CreateText(tracePath))
        {
            runs.WriteLine("run,scenario,planner,layout,seed,draw,draw_seed,experiment_seed,width,height,generator_version,drone_count,starts,radius,speed,step_seconds,failed_count,schedule,applied,missed,recovery,recovery_tick,eligible_tiles,observed_tiles,shared_tiles,coverage_pct,overlap_pct,status_95,time_95_s,finish_s,distance");
            traces.WriteLine("run,time_s,coverage_pct");
            var open = new GridMap(Width, Height);
            GridCell[] anchors = [new(0, 0), new(Width - 1, 0)];
            foreach (var layout in new[] { FieldLayout.SeededPassage, FieldLayout.SeededWoodland })
            foreach (int seed in new[] { 42, 137, 2026, 9001 })
            {
                // Map generation is independent of fleet placement.
                var map = ScenarioMap.Generate(Width, Height, layout, seed, anchors).Map;
                var blocked = open.TraversableCells().Where(c => !map.IsTraversable(c))
                    .Select(c => new[] { c.Column, c.Row }).ToArray();
                for (int draw = 1; draw <= DrawsPerMap; draw++)
                {
                    int drawSeed = unchecked(((experimentSeed * 397 ^ (int)layout) * 397 ^ seed) * 397 ^ draw);
                    var random = new Random(drawSeed);
                    var (starts, voronoi, attempts) = DrawStarts(map, open, random);
                    var ids = Enumerable.Range(1, FleetSize).ToArray();
                    var ticks = Enumerable.Range(2, 17).ToArray();
                    random.Shuffle(ids);
                    random.Shuffle(ticks);
                    var failures = Enumerable.Range(0, FailureCount)
                        .Select(i => new DroneFailure(ids[i], ticks[i])).OrderBy(f => f.Tick).ToArray();
                    int scenario = scenarios.Count + 1;
                    scenarios.Add(new { scenario, blocked, attempts });

                    GridCell[][] Sweep(GridCell[][] routes) => routes.Select((route, i) =>
                        map.ConnectRoute(route.Prepend(starts[i]).ToArray())).ToArray();
                    var planners = new (string Name, GridCell[][] Routes)[]
                    {
                        ("RowBands", Sweep(RowBandPlanner.Plan(open, FleetSize))),
                        ("ContiguousSweep", Sweep(ContiguousSweepPlanner.Plan(open, FleetSize))),
                        ("VoronoiTreeWalk", voronoi.Select(map.ConnectRoute).ToArray()),
                        ("ObstacleTreeWalk", ObstacleCoveragePlanner.Plan(map, starts))
                    };
                    foreach (var (name, routes) in planners)
                    foreach (bool recovery in new[] { false, true })
                    {
                        Measure(++runId, scenario, name, map, routes, failures, recovery,
                            $"{layout},{seed},{draw},{drawSeed},{experimentSeed}", runs, traces);
                    }
                }
            }
        }
        using var template = new StreamReader(typeof(SurveyExperiments).Assembly
            .GetManifestResourceStream("SurveyReport.html")!);
        var data = new { runs = File.ReadAllText(runPath), traces = File.ReadAllText(tracePath), scenarios };
        File.WriteAllText(Path.Combine(directory, "report.html"),
            template.ReadToEnd().Replace("<!--DATA-->", JsonSerializer.Serialize(data)));
        Console.WriteLine($"Wrote {runId} runs and {Path.GetFullPath(Path.Combine(directory, "report.html"))}");
    }

    private static (GridCell[], GridCell[][], int) DrawStarts(GridMap map, GridMap open, Random random)
    {
        var eligible = map.TraversableCells().ToArray();
        for (int attempt = 1; attempt <= 128; attempt++)
        {
            random.Shuffle(eligible);
            var starts = eligible[..FleetSize];
            try
            {
                return (starts, VoronoiTreeWalkPlanner.Plan(open, starts), attempt);
            }
            catch (InvalidOperationException) when (attempt < 128)
            {
                // Reject disconnected discrete Voronoi regions for the entire matched draw.
            }
        }
        throw new InvalidOperationException("Could not sample connected Voronoi regions.");
    }

    private static void Measure(int id, int scenario, string name, GridMap map, GridCell[][] routes,
        DroneFailure[] failures, bool recovery, string settings, TextWriter runs, TextWriter traces)
    {
        var run = new ScenarioRun(map, routes, failures, recovery);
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
        static string Events(IEnumerable<DroneFailure> list) =>
            string.Join("|", list.Select(f => $"{f.DroneNumber}@{f.Tick}"));
        var applied = failures.Where(f => fleet.IsFailed(f.DroneNumber - 1));
        var missed = failures.Where(f => !fleet.IsFailed(f.DroneNumber - 1));
        double overlap = 100.0 * survey.Shared / survey.Eligible;
        string status = threshold.HasValue ? "reached" : "missed";
        runs.WriteLine($"{id},{scenario},{name},{settings},{Width},{Height},{ScenarioMap.GeneratorVersion},{routes.Length},{starts},{Radius},{Speed},{StepSeconds},{failures.Length},{Events(failures)},{Events(applied)},{Events(missed)},{recovery},{run.RecoveryStartTick},{survey.Eligible},{survey.Observed},{survey.Shared},{coverage:F6},{overlap:F6},{status},{threshold},{fleet.Tick * StepSeconds},{fleet.TotalMoves * SurveyObservations.CellSize}");
    }

    private static float X(GridCell cell) => (cell.Column + 0.5f - Width / 2f) * SurveyObservations.CellSize;
    private static float Y(GridCell cell) => (cell.Row + 0.5f - Height / 2f) * SurveyObservations.CellSize;
}
