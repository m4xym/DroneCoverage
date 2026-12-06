namespace DroneCoverage.Core.Tests;

public class ContiguousSweepPlannerTests
{
    [Fact]
    public void EverySupportedFleetSizePreservesTheSweepAndBalancesTheRoutes()
    {
        var sweep = SweepRoute.Generate().ToArray();

        for (int droneCount = 1; droneCount <= SweepRoute.Side; droneCount++)
        {
            var routes = ContiguousSweepPlanner.Plan(droneCount);
            var lengths = routes.Select(route => route.Length).ToArray();
            var combined = routes.SelectMany(route => route).ToArray();

            Assert.Equal(droneCount, routes.Length);
            Assert.All(routes, route => Assert.NotEmpty(route));
            Assert.Equal(sweep, combined);
            Assert.InRange(lengths.Max() - lengths.Min(), 0, 1);
        }
    }

    [Fact]
    public void ThreeDronesStartAtTheExpectedSplitPoints()
    {
        var routes = ContiguousSweepPlanner.Plan(3);

        Assert.Equal(new[] { 34, 33, 33 }, routes.Select(r => r.Length).ToArray());
        Assert.Equal(new GridCell(0, 0), routes[0][0]);
        Assert.Equal(new GridCell(5, 3), routes[1][0]);
        Assert.Equal(new GridCell(7, 6), routes[2][0]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void RejectsUnsupportedFleetSizes(int droneCount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ContiguousSweepPlanner.Plan(droneCount));
    }
}
