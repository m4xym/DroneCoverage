namespace DroneCoverage.Core.Tests;

public class RowBandPlannerTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(10)]
    public void RoutesCoverEveryCellExactlyOnce(int droneCount)
    {
        var routes = RowBandPlanner.Plan(droneCount);
        var cells = routes.SelectMany(route => route).ToArray();

        Assert.Equal(droneCount, routes.Length);
        Assert.All(routes, route => Assert.NotEmpty(route));
        Assert.Equal(100, cells.Length);
        Assert.True(cells.ToHashSet().SetEquals(SweepRoute.Generate()));
    }

    [Fact]
    public void ThreeDronesReceiveFourThreeAndThreeRows()
    {
        var routes = RowBandPlanner.Plan(3);

        Assert.Equal(new[] { 40, 30, 30 }, routes.Select(r => r.Length).ToArray());
        Assert.Equal(new GridCell(0, 0), routes[0][0]);
        Assert.Equal(new GridCell(0, 4), routes[1][0]);
        Assert.Equal(new GridCell(0, 7), routes[2][0]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void RejectsCountsOutsideTheAvailableRows(int droneCount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => RowBandPlanner.Plan(droneCount));
    }
}
