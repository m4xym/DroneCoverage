namespace DroneCoverage.Core;

public static class VoronoiPartition
{
    public static int[,] AssignOwners(IReadOnlyList<GridCell> starts)
    {
        ArgumentNullException.ThrowIfNull(starts);

        if (starts.Count == 0)
            throw new ArgumentException("Provide at least one starting cell.", nameof(starts));

        var uniqueStarts = new HashSet<GridCell>();
        foreach (var start in starts)
        {
            if (start.Column < 0 || start.Column >= SweepRoute.Side ||
                start.Row < 0 || start.Row >= SweepRoute.Side)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(starts), $"Starting cell {start} is outside the field.");
            }

            if (!uniqueStarts.Add(start))
                throw new ArgumentException($"Duplicate starting cell {start}.", nameof(starts));
        }

        var owners = new int[SweepRoute.Side, SweepRoute.Side];

        for (int row = 0; row < SweepRoute.Side; row++)
        {
            for (int column = 0; column < SweepRoute.Side; column++)
            {
                int owner = 0;
                int bestDistance = DistanceSquared(column, row, starts[0]);

                for (int i = 1; i < starts.Count; i++)
                {
                    int distance = DistanceSquared(column, row, starts[i]);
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

    private static int DistanceSquared(int column, int row, GridCell start)
    {
        int dx = column - start.Column;
        int dy = row - start.Row;
        return dx * dx + dy * dy;
    }
}
