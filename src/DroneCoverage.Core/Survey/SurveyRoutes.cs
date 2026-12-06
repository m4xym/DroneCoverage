namespace DroneCoverage.Core;

public static class SurveyRoutes
{
    public static GridCell[] ConnectRoute(this GridMap navigation, GridCell[] preferred)
    {
        var route = new List<GridCell>();

        foreach (GridCell target in preferred)
        {
            if (!navigation.IsTraversable(target))
                continue;

            if (route.Count == 0)
            {
                route.Add(target);
                continue;
            }

            GridCell from = route[^1];
            int distance = Math.Abs(from.Column - target.Column)
                + Math.Abs(from.Row - target.Row);

            if (distance == 1)
                route.Add(target);
            else if (distance > 1)
                AppendDetour(navigation, from, target, route);
        }

        if (route.Count == 0)
            throw new InvalidOperationException("A drone's assigned region has no open cells.");

        return route.ToArray();
    }

    private static void AppendDetour(GridMap navigation, GridCell from, GridCell target, List<GridCell> route)
    {
        var parent = new Dictionary<GridCell, GridCell> { [from] = from };
        var queue = new Queue<GridCell>();
        queue.Enqueue(from);

        while (queue.TryDequeue(out GridCell current))
        {
            if (current == target)
            {
                var path = new Stack<GridCell>();
                for (GridCell p = target; p != from; p = parent[p])
                    path.Push(p);

                route.AddRange(path);
                return;
            }

            foreach (GridCell next in navigation.Neighbors(current))
            {
                if (parent.TryAdd(next, current))
                    queue.Enqueue(next);
            }
        }

        throw new InvalidOperationException(
            $"No route from {from} to {target}. Check the layout and terrain combination.");
    }
}
