namespace DroneCoverage.Core;

public static class SweepRoute
{
    public const int Side = GridMap.DefaultSide;

    public static IEnumerable<GridCell> Generate() =>
        Generate(GridMap.Default);

    public static IEnumerable<GridCell> Generate(int firstRow, int rowCount) =>
        Generate(GridMap.Default, firstRow, rowCount);

    public static IEnumerable<GridCell> Generate(GridMap map) =>
        Generate(map, 0, map.Height);

    public static IEnumerable<GridCell> Generate(GridMap map, int firstRow, int rowCount)
    {
        if (map.HasBlockedCells)
            throw new ArgumentException("A row sweep requires an open field.", nameof(map));

        ArgumentOutOfRangeException.ThrowIfNegative(firstRow);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowCount);

        if (firstRow >= map.Height)
            throw new ArgumentOutOfRangeException(nameof(firstRow));

        if (rowCount > map.Height - firstRow)
            throw new ArgumentOutOfRangeException(nameof(rowCount));

        for (int localRow = 0; localRow < rowCount; localRow++)
        {
            int row = firstRow + localRow;

            for (int offset = 0; offset < map.Width; offset++)
            {
                int column = localRow % 2 == 0 ? offset : map.Width - 1 - offset;
                yield return new GridCell(column, row);
            }
        }
    }
}
