namespace DroneCoverage.Core;

public static class RowBandPlanner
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

        var routes = new GridCell[droneCount][];
        int rowsPerDrone = map.Height / droneCount;
        int extraRows = map.Height % droneCount;
        int firstRow = 0;

        for (int i = 0; i < droneCount; i++)
        {
            int rowCount = rowsPerDrone;
            if (i < extraRows)
                rowCount++;

            routes[i] = SweepRoute.Generate(map, firstRow, rowCount).ToArray();
            firstRow += rowCount;
        }

        return routes;
    }
}
