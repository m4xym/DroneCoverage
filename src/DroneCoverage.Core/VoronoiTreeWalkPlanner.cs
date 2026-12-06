namespace DroneCoverage.Core;

public static class VoronoiTreeWalkPlanner
{
    private static readonly (int Column, int Row)[] Directions =
    {
        (1, 0),   // right
        (0, 1),   // down
        (-1, 0),  // left
        (0, -1)   // up
    };

    public static GridCell[][] Plan(IReadOnlyList<GridCell> starts)
    {
        var owners = VoronoiPartition.AssignOwners(starts);
        var sizes = new int[starts.Count];

        foreach (int owner in owners)
            sizes[owner]++;

        var routes = new GridCell[starts.Count][];

        for (int i = 0; i < starts.Count; i++)
            routes[i] = WalkTerritory(owners, i, starts[i], sizes[i]);

        return routes;
    }

    private static GridCell[] WalkTerritory(
        int[,] owners, int owner, GridCell start, int territorySize)
    {
        var visited = new HashSet<GridCell> { start };
        var route = new List<GridCell> { start };

        void Explore(GridCell current)
        {
            foreach (var direction in Directions)
            {
                int column = current.Column + direction.Column;
                int row = current.Row + direction.Row;

                if (column < 0 || column >= owners.GetLength(0) ||
                    row < 0 || row >= owners.GetLength(1))
                    continue;

                var next = new GridCell(column, row);
                if (owners[column, row] != owner || !visited.Add(next))
                    continue;

                route.Add(next);
                Explore(next);
                route.Add(current);
            }
        }

        Explore(start);

        if (visited.Count != territorySize)
        {
            throw new InvalidOperationException(
                $"Drone{owner + 1} can reach {visited.Count} of its " +
                $"{territorySize} assigned cells using edge-adjacent moves.");
        }

        return route.ToArray();
    }
}
