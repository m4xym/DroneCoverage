namespace DroneCoverage.Core;

public static class ContiguousSweepPlanner
{
    public static GridCell[][] Plan(int droneCount) =>
        Plan(GridMap.Default, droneCount);

    public static GridCell[][] Plan(GridMap map, int droneCount)
    {
        if (droneCount < 1 || droneCount > map.Height)
        {
            throw new ArgumentOutOfRangeException(
                nameof(droneCount), $"Choose between 1 and {map.Height} drones.");
        }

        var sweep = SweepRoute.Generate(map).ToArray();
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
