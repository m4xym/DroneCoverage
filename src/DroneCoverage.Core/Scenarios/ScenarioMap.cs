namespace DroneCoverage.Core;

public enum FieldLayout
{
    Open = 0,
    WallWithGap = 1,
    SeededPassage = 2,
    SeededWoodland = 3
}

public sealed record GeneratedField(GridMap Map, IReadOnlySet<GridCell> Trees);

public static class ScenarioMap
{
    public const int GeneratorVersion = 1;

    public static GridMap Create(
        int width,
        int height,
        FieldLayout layout,
        IReadOnlySet<GridCell> trees)
    {
        if (layout == FieldLayout.Open)
            return new GridMap(width, height, trees);

        if (layout != FieldLayout.WallWithGap)
        {
            throw new ArgumentException(
                "Use Generate for a seeded layout.", nameof(layout));
        }

        int wallColumn = (width - 1) / 2;
        int gapRow = 2 * height / 3;
        return CreatePassage(width, height, wallColumn, gapRow, trees);
    }

    public static GeneratedField Generate(
        int width,
        int height,
        FieldLayout layout,
        int seed,
        IReadOnlyList<GridCell> starts)
    {
        ArgumentNullException.ThrowIfNull(starts);

        var open = new GridMap(width, height);
        var reserved = new HashSet<GridCell>();

        foreach (var start in starts)
        {
            if (!open.Contains(start) || !reserved.Add(start))
            {
                throw new ArgumentException(
                    $"Starting cell {start} is outside the map or duplicated.",
                    nameof(starts));
            }
        }

        if (reserved.Count == 0)
            throw new ArgumentException("Provide at least one drone start.", nameof(starts));

        var random = new MapRandom(seed);
        var trees = new HashSet<GridCell>();

        switch (layout)
        {
            case FieldLayout.SeededPassage:
                {
                    if (width < 3 || height < 2)
                        throw new ArgumentException("A passage requires at least 3 columns and 2 rows.");

                    // Every start remains on open ground regardless of the chosen gap.
                    var columns = Enumerable.Range(1, width - 2)
                        .Where(column => !reserved.Any(start => start.Column == column))
                        .ToArray();

                    if (columns.Length == 0)
                    {
                        throw new ArgumentException(
                            "The starts occupy every possible interior wall column.",
                            nameof(starts));
                    }

                    int wallColumn = columns[random.Next(columns.Length)];
                    int gapRow = random.Next(height);
                    var map = CreatePassage(width, height, wallColumn, gapRow, trees);
                    return new GeneratedField(map, trees);
                }

            case FieldLayout.SeededWoodland:
                {
                    if (width < 4 || height < 4)
                        throw new ArgumentException("A woodland requires at least 4 columns and 4 rows.");

                    // Each candidate grove occupies a 2 × 2 block. A clear lane
                    // separates neighboring blocks, and the outside border stays open.
                    for (int row = 1; row + 2 < height; row += 3)
                    {
                        for (int column = 1; column + 2 < width; column += 3)
                        {
                            if (random.Next(100) >= 65)
                                continue;

                            // Three trees in an L shape. Vary the missing corner.
                            int opening = random.Next(4);

                            for (int corner = 0; corner < 4; corner++)
                            {
                                var cell = new GridCell(
                                    column + corner % 2,
                                    row + corner / 2);

                                if (corner != opening && !reserved.Contains(cell))
                                    trees.Add(cell);
                            }
                        }
                    }

                    return new GeneratedField(new GridMap(width, height, trees), trees);
                }

            default:
                throw new ArgumentException("Choose a seeded layout.", nameof(layout));
        }
    }

    private static GridMap CreatePassage(
        int width,
        int height,
        int wallColumn,
        int gapRow,
        IReadOnlySet<GridCell> trees)
    {
        if (width < 3 || height < 2)
            throw new ArgumentException("A passage requires at least 3 columns and 2 rows.");

        var blocked = new HashSet<GridCell>(trees);

        for (int row = 0; row < height; row++)
        {
            var cell = new GridCell(wallColumn, row);

            if (trees.Contains(cell))
                throw new ArgumentException($"Tree {cell} overlaps the wall or its passage.");

            if (row != gapRow)
                blocked.Add(cell);
        }

        return new GridMap(width, height, blocked);
    }

    // A fixed integer generator keeps version-1 seeds reproducible across
    // the .NET runtimes used by Godot and the experiment runner.
    private sealed class MapRandom
    {
        private uint state;

        public MapRandom(int seed) => state = unchecked((uint)seed);

        public int Next(int exclusiveMax)
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return (int)(((ulong)state * (uint)exclusiveMax) >> 32);
        }
    }
}
