namespace DroneCoverage.Core;

public sealed class GridMap
{
    public const int DefaultSide = 10;

    public static GridMap Default { get; } = new(DefaultSide, DefaultSide);

    private static readonly (int Column, int Row)[] Directions =
    {
        (1, 0), (0, 1), (-1, 0), (0, -1)
    };

    private readonly HashSet<GridCell> blocked;

    public int Width { get; }
    public int Height { get; }
    public int TraversableCellCount { get; }
    public bool HasBlockedCells => blocked.Count > 0;

    public GridMap(int width, int height, IEnumerable<GridCell>? blockedCells = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        Width = width;
        Height = height;
        int area = checked(width * height);

        blocked = blockedCells?.ToHashSet() ?? new HashSet<GridCell>();

        foreach (var cell in blocked)
        {
            if (!Contains(cell))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(blockedCells), $"Blocked cell {cell} is outside the map.");
            }
        }

        TraversableCellCount = area - blocked.Count;
    }

    public bool Contains(GridCell cell) =>
        cell.Column >= 0 && cell.Column < Width &&
        cell.Row >= 0 && cell.Row < Height;

    public bool IsTraversable(GridCell cell) =>
        Contains(cell) && !blocked.Contains(cell);

    public IEnumerable<GridCell> TraversableCells()
    {
        for (int row = 0; row < Height; row++)
        {
            for (int column = 0; column < Width; column++)
            {
                var cell = new GridCell(column, row);
                if (IsTraversable(cell))
                    yield return cell;
            }
        }
    }

    public IEnumerable<GridCell> Neighbors(GridCell cell)
    {
        if (!IsTraversable(cell))
            yield break;

        foreach (var direction in Directions)
        {
            var next = new GridCell(
                cell.Column + direction.Column,
                cell.Row + direction.Row);

            if (IsTraversable(next))
                yield return next;
        }
    }
}
