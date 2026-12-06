namespace DroneCoverage.Core;

internal static class RecoveryPlanner
{
    public static GridCell[]? PathToNearest(
        GridMap map, GridCell start, HashSet<GridCell> targets)
    {
        if (targets.Count == 0)
            return null;

        if (!map.HasBlockedCells)
            return OpenFieldPath(start, targets);

        var queue = new Queue<GridCell>();
        var parent = new Dictionary<GridCell, GridCell> { [start] = start };
        queue.Enqueue(start);

        while (queue.TryDequeue(out var cell))
        {
            if (targets.Contains(cell))
            {
                var path = new List<GridCell>();

                for (var current = cell; current != start; current = parent[current])
                    path.Add(current);

                path.Reverse();
                return path.ToArray();
            }

            foreach (var next in map.Neighbors(cell))
            {
                if (parent.TryAdd(next, cell))
                    queue.Enqueue(next);
            }
        }

        return null;
    }

    private static GridCell[] OpenFieldPath(GridCell start, HashSet<GridCell> targets)
    {
        var target = targets
            .OrderBy(cell => Math.Abs(cell.Column - start.Column)
                           + Math.Abs(cell.Row - start.Row))
            .ThenBy(cell => cell.Row)
            .ThenBy(cell => cell.Column)
            .First();

        var path = new List<GridCell>();
        var current = start;

        while (current.Column != target.Column)
        {
            current = current with
            {
                Column = current.Column + Math.Sign(target.Column - current.Column)
            };
            path.Add(current);
        }

        while (current.Row != target.Row)
        {
            current = current with
            {
                Row = current.Row + Math.Sign(target.Row - current.Row)
            };
            path.Add(current);
        }

        return path.ToArray();
    }
}
