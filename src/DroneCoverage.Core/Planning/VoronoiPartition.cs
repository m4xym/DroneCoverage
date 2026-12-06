namespace DroneCoverage.Core;

public static class VoronoiPartition
{
    public static int[,] AssignOwners(IReadOnlyList<GridCell> starts) =>
        AssignOwners(GridMap.Default, starts);

    public static int[,] AssignOwners(GridMap map, IReadOnlyList<GridCell> starts)
    {
        ArgumentNullException.ThrowIfNull(starts);

        if (map.HasBlockedCells)
        {
            throw new ArgumentException(
                "Euclidean partitioning requires an open field.", nameof(map));
        }

        if (starts.Count == 0)
            throw new ArgumentException("Provide at least one starting cell.", nameof(starts));

        var uniqueStarts = new HashSet<GridCell>();

        foreach (var start in starts)
        {
            if (!map.Contains(start))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(starts), $"Starting cell {start} is outside the field.");
            }

            if (!uniqueStarts.Add(start))
                throw new ArgumentException($"Duplicate starting cell {start}.", nameof(starts));
        }

        var owners = new int[map.Width, map.Height];

        for (int row = 0; row < map.Height; row++)
        {
            for (int column = 0; column < map.Width; column++)
            {
                int owner = 0;
                long bestDistance = DistanceSquared(column, row, starts[0]);

                for (int i = 1; i < starts.Count; i++)
                {
                    long distance = DistanceSquared(column, row, starts[i]);
                    if (distance < bestDistance)
                    {
                        owner = i;
                        bestDistance = distance;
                    }
                }

                owners[column, row] = owner;
            }
        }

        return owners;
    }

    private static long DistanceSquared(int column, int row, GridCell start)
    {
        long dx = (long)column - start.Column;
        long dy = (long)row - start.Row;
        return dx * dx + dy * dy;
    }
}
