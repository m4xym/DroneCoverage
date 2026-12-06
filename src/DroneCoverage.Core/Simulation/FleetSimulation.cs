namespace DroneCoverage.Core;

public sealed class FleetSimulation
{
    private readonly GridMap map;
    private readonly List<GridCell>[] routes;
    private readonly int[] cursors;
    private readonly bool[] failed;
    private readonly List<HashSet<GridCell>> abandonedAreas = new();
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

    public void FailDrone(int drone)
    {
        if (failed[drone])
            return;

        failed[drone] = true;
        var abandoned = routes[drone].Skip(cursors[drone] + 1).ToHashSet();
        abandoned.ExceptWith(covered);
        if (abandoned.Count > 0)
            abandonedAreas.Add(abandoned);
    }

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
        if (FullCoverageTick.HasValue)
            return false;

        // Preserve end-of-route cleanup for custom plans with unassigned cells.
        if (abandonedAreas.Count == 0 && IsFinished)
            abandonedAreas.Add(map.TraversableCells().Where(cell => !covered.Contains(cell)).ToHashSet());

        if (abandonedAreas.Count == 0)
            return false;

        var idle = Enumerable.Range(0, DroneCount)
            .Where(i => !failed[i] && !CanMove(i)).ToList();
        if (idle.Count == 0)
            return false;

        var reserved = new HashSet<GridCell>(covered);
        for (int i = 0; i < DroneCount; i++)
            if (CanMove(i))
                reserved.UnionWith(routes[i].Skip(cursors[i] + 1));

        bool assigned = false;
        while (idle.Count > 0)
        {
            foreach (var area in abandonedAreas)
                area.ExceptWith(reserved);
            abandonedAreas.RemoveAll(area => area.Count == 0);

            int helper = -1;
            HashSet<GridCell>? work = null;
            GridCell[]? shortest = null;
            foreach (int drone in idle)
            {
                foreach (var area in abandonedAreas)
                {
                    var path = RecoveryPlanner.PathToNearest(map, Position(drone), area);
                    if (path != null && (shortest == null || path.Length < shortest.Length))
                    {
                        helper = drone;
                        work = area;
                        shortest = path;
                    }
                }
            }

            if (shortest == null || work == null)
                break;

            // Reserve the helper's full route before matching the next idle drone.
            var leg = shortest;
            while (leg is { Length: > 0 })
            {
                routes[helper].AddRange(leg);
                reserved.UnionWith(leg);
                work.ExceptWith(leg);
                leg = RecoveryPlanner.PathToNearest(map, leg[^1], work);
            }
            if (work.Count == 0)
                abandonedAreas.Remove(work);
            idle.Remove(helper);
            assigned = true;
        }

        return assigned;
    }
}
