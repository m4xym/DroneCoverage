namespace DroneCoverage.Core;

public sealed class FleetSimulation
{
    private readonly GridMap map;
    private readonly List<GridCell>[] routes;
    private readonly int[] cursors;
    private readonly bool[] failed;
    private readonly HashSet<GridCell> covered = new();

    public int Tick { get; private set; }
    public int TotalMoves { get; private set; }
    public int CoveredCells => covered.Count;
    public int TargetCellCount => map.TraversableCellCount;
    public int? FullCoverageTick { get; private set; }
    public int DroneCount => routes.Length;
    public bool IsFinished => !Enumerable.Range(0, DroneCount).Any(CanMove);

    public FleetSimulation(GridCell[][] plannedRoutes)
        : this(GridMap.Default, plannedRoutes)
    {
    }

    public FleetSimulation(GridMap map, GridCell[][] plannedRoutes)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(plannedRoutes);

        if (plannedRoutes.Length == 0 ||
            plannedRoutes.Any(route => route is null || route.Length == 0))
        {
            throw new ArgumentException(
                "Provide at least one drone and a starting cell for each route.",
                nameof(plannedRoutes));
        }

        this.map = map;

        foreach (var route in plannedRoutes)
        {
            for (int i = 0; i < route.Length; i++)
            {
                var cell = route[i];

                if (!map.IsTraversable(cell))
                {
                    throw new ArgumentException(
                        $"Route contains an out-of-bounds or blocked cell: {cell}.",
                        nameof(plannedRoutes));
                }

                if (i == 0)
                    continue;

                var previous = route[i - 1];
                int distance = Math.Abs(cell.Column - previous.Column)
                             + Math.Abs(cell.Row - previous.Row);

                if (distance != 1)
                {
                    throw new ArgumentException(
                        $"Route must move one edge from {previous} to {cell}.",
                        nameof(plannedRoutes));
                }
            }
        }

        routes = plannedRoutes.Select(route => route.ToList()).ToArray();
        cursors = new int[routes.Length];
        failed = new bool[routes.Length];

        foreach (var route in routes)
            covered.Add(route[0]);

        RecordFullCoverage();
    }

    public GridCell Position(int drone) => routes[drone][cursors[drone]];

    public bool IsFailed(int drone) => failed[drone];

    public void FailDrone(int drone) => failed[drone] = true;

    public bool Advance()
    {
        if (IsFinished)
            return false;

        Tick++;

        for (int drone = 0; drone < DroneCount; drone++)
        {
            if (!CanMove(drone))
                continue;

            cursors[drone]++;
            covered.Add(Position(drone));
            TotalMoves++;
        }

        RecordFullCoverage();
        return true;
    }

    private bool CanMove(int drone) =>
        !failed[drone] && cursors[drone] + 1 < routes[drone].Count;

    private void RecordFullCoverage()
    {
        if (CoveredCells == TargetCellCount)
            FullCoverageTick ??= Tick;
    }

    public bool TryAssignRecovery()
    {
        if (!IsFinished || FullCoverageTick.HasValue)
            return false;

        var remaining = map.TraversableCells()
            .Where(cell => !covered.Contains(cell))
            .ToHashSet();

        int helper = -1;
        GridCell[]? path = null;

        for (int drone = 0; drone < DroneCount; drone++)
        {
            if (failed[drone])
                continue;

            var candidate = RecoveryPlanner.PathToNearest(
                map, Position(drone), remaining);

            if (candidate is not null && (path is null || candidate.Length < path.Length))
            {
                helper = drone;
                path = candidate;
            }
        }

        if (path is null)
            return false;

        while (path is { Length: > 0 })
        {
            routes[helper].AddRange(path);
            remaining.ExceptWith(path);
            path = RecoveryPlanner.PathToNearest(map, path[^1], remaining);
        }

        return true;
    }
}
