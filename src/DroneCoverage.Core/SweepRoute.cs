namespace DroneCoverage.Core;

public static class SweepRoute
{
    public const int Side = 10;

    public static IEnumerable<GridCell> Generate()
    {
        for (int row = 0; row < Side; row++)
        {
            for (int offset = 0; offset < Side; offset++)
            {
                int column = row % 2 == 0
                    ? offset
                    : Side - 1 - offset;

                yield return new GridCell(column, row);
            }
        }
    }
}
