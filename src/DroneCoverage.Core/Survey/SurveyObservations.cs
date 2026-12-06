namespace DroneCoverage.Core;

public enum SurveyGround
{
    Open,
    Mountain,
    Gorge,
    Woodland,
    Building
}

public sealed class SurveyObservations
{
    public const int TilesPerCell = 8;
    public const float CellSize = 12f;
    private const float TileSize = CellSize / TilesPerCell;
    private readonly GridMap map;
    private readonly SurveyGround[,] terrain;
    private readonly ulong[] observers;
    private readonly int[] totals = new int[Enum.GetValues<SurveyGround>().Length];
    private readonly int[,] counts;
    private readonly List<(float X, float Y, float HalfWidth, float HalfDepth)> buildings = new();
    private readonly List<ulong> buildingObservers = new();
    private readonly int[] buildingCounts = new int[64];

    public int Observed { get; private set; }
    public int Shared { get; private set; }
    public int Eligible { get; }
    public int ObservedBuildings => buildingObservers.Count(mask => mask != 0);
    public int ObservedTiles(int drone)
    {
        int sum = 0;
        for (int kind = 0; kind < totals.Length; kind++)
            sum += counts[drone, kind];
        return sum;
    }

    public int BuildingCount(int drone) => buildingCounts[drone];
    public double? Percent(int drone, SurveyGround kind) => totals[(int)kind] == 0
        ? null : 100.0 * counts[drone, (int)kind] / totals[(int)kind];

    public SurveyObservations(GridMap map, SurveyGround[,] terrain)
    {
        this.map = map;
        this.terrain = terrain;
        counts = new int[64, totals.Length];
        observers = new ulong[checked(map.Width * map.Height * TilesPerCell * TilesPerCell)];
        foreach (var cell in map.TraversableCells())
            totals[(int)terrain[cell.Column, cell.Row]] += TilesPerCell * TilesPerCell;
        Eligible = totals.Sum();
    }

    public void AddBuilding(float x, float y, float width, float depth)
    {
        buildings.Add((x, y, width / 2, depth / 2));
        buildingObservers.Add(0);
    }

    // Every core grid move follows one axis. Distance to its swept sensor
    // footprint therefore reduces to two interval gaps, including at spawn.
    public void Scan(int drone, float x0, float y0, float x1, float y1, float radius,
        Action<int, bool>? onColorChanged = null)
    {
        if ((uint)drone >= 64 || radius < 0 || (x0 != x1 && y0 != y1))
            throw new ArgumentException("Expected a valid drone and an axis-aligned sensor sweep.");

        ulong bit = 1UL << drone;
        float left = Math.Min(x0, x1), right = Math.Max(x0, x1);
        float top = Math.Min(y0, y1), bottom = Math.Max(y0, y1);
        float squared = radius * radius;
        for (int i = 0; i < buildings.Count; i++)
        {
            if ((buildingObservers[i] & bit) != 0)
                continue;
            var b = buildings[i];
            float dx = Gap(b.X, left, right, b.HalfWidth);
            float dy = Gap(b.Y, top, bottom, b.HalfDepth);
            if (dx * dx + dy * dy <= squared)
            {
                buildingObservers[i] |= bit;
                buildingCounts[drone]++;
            }
        }

        int columns = map.Width * TilesPerCell, rows = map.Height * TilesPerCell;
        float halfWidth = columns * TileSize / 2, halfDepth = rows * TileSize / 2;
        int firstX = Index(left - radius, halfWidth, columns);
        int lastX = Index(right + radius, halfWidth, columns);
        int firstY = Index(top - radius, halfDepth, rows);
        int lastY = Index(bottom + radius, halfDepth, rows);
        for (int y = firstY; y <= lastY; y++)
        for (int x = firstX; x <= lastX; x++)
        {
            int i = y * columns + x;
            ulong previous = observers[i];
            if ((previous & bit) != 0 || !map.IsTraversable(new GridCell(x / TilesPerCell, y / TilesPerCell)))
                continue;
            float dx = Gap((x + 0.5f) * TileSize - halfWidth, left, right, 0);
            float dy = Gap((y + 0.5f) * TileSize - halfDepth, top, bottom, 0);
            if (dx * dx + dy * dy > squared)
                continue;

            observers[i] |= bit;
            counts[drone, (int)terrain[x / TilesPerCell, y / TilesPerCell]]++;
            if (previous == 0)
            {
                Observed++;
                onColorChanged?.Invoke(i, false);
            }
            else if ((previous & (previous - 1)) == 0)
            {
                Shared++;
                onColorChanged?.Invoke(i, true);
            }
        }
    }

    private static float Gap(float center, float min, float max, float halfSize) =>
        Math.Max(0, Math.Max(min - center, center - max) - halfSize);

    private static int Index(float position, float halfExtent, int count) =>
        Math.Clamp((int)MathF.Floor((position + halfExtent) / TileSize), 0, count - 1);
}
