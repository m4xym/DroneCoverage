namespace DroneCoverage.Core;

public static class VoronoiTreeWalkPlanner
{
    public static GridCell[][] Plan(IReadOnlyList<GridCell> starts) =>
        Plan(GridMap.Default, starts);

    public static GridCell[][] Plan(GridMap map, IReadOnlyList<GridCell> starts)
    {
        var owners = VoronoiPartition.AssignOwners(map, starts);
        var sizes = new int[starts.Count];

        foreach (int owner in owners)
            sizes[owner]++;

        var routes = new GridCell[starts.Count][];

        for (int i = 0; i < starts.Count; i++)
            routes[i] = WalkTerritory(map, owners, i, starts[i], sizes[i]);

        return routes;
    }

    private static GridCell[] WalkTerritory(
        GridMap map, int[,] owners, int owner, GridCell start, int territorySize)
    {
        var visited = new HashSet<GridCell> { start };
        var route = new List<GridCell> { start };

        var stack = new Stack<(GridCell Cell, IEnumerator<GridCell> Neighbors)>();
        stack.Push((start, map.Neighbors(start).GetEnumerator()));

        while (stack.TryPeek(out var frame))
        {
            if (frame.Neighbors.MoveNext())
            {
                var next = frame.Neighbors.Current;
                if (owners[next.Column, next.Row] != owner || !visited.Add(next))
                    continue;

                route.Add(next);
                stack.Push((next, map.Neighbors(next).GetEnumerator()));
                continue;
            }

            frame.Neighbors.Dispose();
            stack.Pop();
            if (stack.TryPeek(out var parent))
                route.Add(parent.Cell);
        }

        if (visited.Count != territorySize)
        {
            throw new InvalidOperationException(
                $"Drone{owner + 1} can reach {visited.Count} of its " +
                $"{territorySize} assigned cells using edge-adjacent moves.");
        }

        return route.ToArray();
    }
}
