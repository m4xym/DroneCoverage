namespace DroneCoverage.Core;

public static class RowBandPlanner
{
    public static GridCell[][] Plan(int droneCount)
    {
        if (droneCount < 1 || droneCount > SweepRoute.Side)
        {
            throw new ArgumentOutOfRangeException(
                nameof(droneCount),
                $"Choose between 1 and {SweepRoute.Side} drones.");
        }

        var routes = new GridCell[droneCount][];
        int rowsPerDrone = SweepRoute.Side / droneCount;
        int extraRows = SweepRoute.Side % droneCount;
        int firstRow = 0;

        for (int i = 0; i < droneCount; i++)
        {
            int rowCount = rowsPerDrone;
            if (i < extraRows)
                rowCount++;

            routes[i] = SweepRoute.Generate(firstRow, rowCount).ToArray();
            firstRow += rowCount;
        }

        return routes;
    }
}
