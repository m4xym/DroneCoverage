namespace DroneCoverage.Core;

public static class SweepRoute
{
    public const int Side = 10;

    public static IEnumerable<GridCell> Generate() => Generate(0, Side);

    public static IEnumerable<GridCell> Generate(int firstRow, int rowCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(firstRow);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowCount);

        if (firstRow >= Side)
            throw new ArgumentOutOfRangeException(nameof(firstRow));

        if (rowCount > Side - firstRow)
            throw new ArgumentOutOfRangeException(nameof(rowCount));

        for (int localRow = 0; localRow < rowCount; localRow++)
        {
            int row = firstRow + localRow;

            for (int offset = 0; offset < Side; offset++)
            {
                int column = localRow % 2 == 0
                    ? offset
                    : Side - 1 - offset;

                yield return new GridCell(column, row);
            }
        }
    }
}
