namespace DroneCoverage.Core;

public enum FieldLayout
{
    Open = 0,
    WallWithGap = 1
}

public static class ScenarioMap
{
    public static GridMap Create(int width, int height, FieldLayout layout, IReadOnlySet<GridCell> trees)
    {
        var blocked = new HashSet<GridCell>(trees);

        if (layout == FieldLayout.WallWithGap)
        {
            if (width < 3 || height < 2)
            {
                throw new ArgumentException(
                    "The wall-with-gap layout requires at least 3 columns and 2 rows.");
            }

            int wallColumn = (width - 1) / 2;
            int gapRow = 2 * height / 3;

            for (int row = 0; row < height; row++)
            {
                var cell = new GridCell(wallColumn, row);

                if (trees.Contains(cell))
                {
                    throw new ArgumentException(
                        $"Tree {cell} overlaps the wall or its passage. " +
                        "Place it on either side of the wall.");
                }

                if (row != gapRow)
                    blocked.Add(cell);
            }
        }

        return new GridMap(width, height, blocked);
    }
}
