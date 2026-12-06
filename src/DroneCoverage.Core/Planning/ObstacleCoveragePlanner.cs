namespace DroneCoverage.Core;

public static class ObstacleCoveragePlanner
{
    public static GridCell[][] Plan(GridMap map, IReadOnlyList<GridCell> starts)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(starts);

        if (starts.Count == 0)
            throw new ArgumentException("Provide at least one starting cell.", nameof(starts));

        var queue = new Queue<GridCell>();
        var children = new Dictionary<GridCell, List<GridCell>>();

        for (int drone = 0; drone < starts.Count; drone++)
        {
            var start = starts[drone];

            if (!map.IsTraversable(start))
                throw new ArgumentException($"Invalid starting cell {start}.", nameof(starts));

            if (!children.TryAdd(start, new List<GridCell>()))
                throw new ArgumentException($"Duplicate starting cell {start}.", nameof(starts));

            queue.Enqueue(start);
        }

        while (queue.TryDequeue(out var cell))
        {
            foreach (var next in map.Neighbors(cell))
            {
                if (children.ContainsKey(next))
                    continue;

                children[cell].Add(next);
                children.Add(next, new List<GridCell>());
                queue.Enqueue(next);
            }
        }

        if (children.Count != map.TraversableCellCount)
        {
            int unreachable = map.TraversableCellCount - children.Count;
            throw new InvalidOperationException(
                $"{unreachable} traversable cells cannot be reached from any drone start.");
        }

        return starts.Select(start => WalkTree(start, children)).ToArray();
    }

    private static GridCell[] WalkTree(
        GridCell start, Dictionary<GridCell, List<GridCell>> children)
    {
        var route = new List<GridCell> { start };
        var stack = new Stack<(GridCell Cell, int NextChild)>();
        stack.Push((start, 0));

        while (stack.TryPop(out var frame))
        {
            var branches = children[frame.Cell];

            if (frame.NextChild == branches.Count)
            {
                if (stack.TryPeek(out var parent))
                    route.Add(parent.Cell);

                continue;
            }

            var child = branches[frame.NextChild];
            stack.Push((frame.Cell, frame.NextChild + 1));
            route.Add(child);
            stack.Push((child, 0));
        }

        return route.ToArray();
    }
}
