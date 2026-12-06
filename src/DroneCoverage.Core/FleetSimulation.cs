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
            foreach (var cell in route)
            {
                if (!map.IsTraversable(cell))
                {
                    throw new ArgumentException(
                        $"Route contains an out-of-bounds or blocked cell: {cell}.",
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

        var survivors = Enumerable.Range(0, DroneCount)
            .Where(drone => !failed[drone])
            .ToArray();

        if (survivors.Length == 0)
            return false;

        if (map.HasBlockedCells)
        {
            throw new InvalidOperationException(
                "Recovery on blocked maps requires obstacle-aware routing.");
        }

        var remaining = map.TraversableCells()
            .Where(cell => !covered.Contains(cell))
            .ToHashSet();

        int Distance(GridCell a, GridCell b) =>
            Math.Abs(a.Column - b.Column) + Math.Abs(a.Row - b.Row);

        GridCell Nearest(GridCell from) => remaining
            .OrderBy(cell => Distance(from, cell))
            .ThenBy(cell => cell.Row)
            .ThenBy(cell => cell.Column)
            .First();

        int helper = survivors
            .OrderBy(drone => Distance(Position(drone), Nearest(Position(drone))))
            .ThenBy(drone => drone)
            .First();

        var current = Position(helper);

        while (remaining.Count > 0)
        {
            var target = Nearest(current);

            while (current != target)
            {
                if (current.Column != target.Column)
                {
                    current = current with
                    {
                        Column = current.Column + Math.Sign(target.Column - current.Column)
                    };
                }
                else
                {
                    current = current with
                    {
                        Row = current.Row + Math.Sign(target.Row - current.Row)
                    };
                }

                routes[helper].Add(current);
                remaining.Remove(current);
            }
        }

        return true;
    }
}
