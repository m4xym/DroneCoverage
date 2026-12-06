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

        void Explore(GridCell current)
        {
            foreach (var next in map.Neighbors(current))
            {
                if (owners[next.Column, next.Row] != owner || !visited.Add(next))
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
