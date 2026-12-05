namespace DroneCoverage.Core;

public static class ContiguousSweepPlanner
{
    public static GridCell[][] Plan(int droneCount)
    {
        if (droneCount < 1 || droneCount > SweepRoute.Side)
        {
            throw new ArgumentOutOfRangeException(
                nameof(droneCount),
                $"Choose between 1 and {SweepRoute.Side} drones.");
        }

        var sweep = SweepRoute.Generate().ToArray();
        var routes = new GridCell[droneCount][];

        int cellsPerDrone = sweep.Length / droneCount;
        int extraCells = sweep.Length % droneCount;
        int start = 0;

        for (int i = 0; i < droneCount; i++)
        {
            int length = cellsPerDrone;
            if (i < extraCells)
                length++;

            routes[i] = sweep[start..(start + length)];
            start += length;
        }

        return routes;
    }
}
