namespace DroneCoverage.Core.Tests;

public class VoronoiTreeWalkPlannerTests
{
    [Fact]
    public void ThreeCornerRoutesCoverTheirOwnTerritoriesAndReturnToStart()
    {
        var starts = new[]
        {
            new GridCell(0, 0),
            new GridCell(9, 0),
            new GridCell(0, 9)
        };

        var owners = VoronoiPartition.AssignOwners(starts);
        var routes = VoronoiTreeWalkPlanner.Plan(starts);

        Assert.Equal(starts.Length, routes.Length);
        Assert.Equal(new[] { 48, 78, 68 }, routes.Select(r => r.Length - 1).ToArray());

        for (int i = 0; i < routes.Length; i++)
        {
            var route = routes[i];
            var expected = new HashSet<GridCell>();

            for (int row = 0; row < SweepRoute.Side; row++)
            {
                for (int column = 0; column < SweepRoute.Side; column++)
                {
                    if (owners[column, row] == i)
                        expected.Add(new GridCell(column, row));
                }
            }

            Assert.Equal(starts[i], route[0]);
            Assert.Equal(starts[i], route[^1]);
            Assert.True(expected.SetEquals(route));

            for (int j = 1; j < route.Length; j++)
            {
                int dx = Math.Abs(route[j].Column - route[j - 1].Column);
                int dy = Math.Abs(route[j].Row - route[j - 1].Row);
                Assert.Equal(1, dx + dy);
            }
        }
    }

    [Fact]
    public void ADroneAssignedOneCellStaysAtItsStart()
    {
        var starts = new[]
        {
            new GridCell(0, 0),
            new GridCell(1, 0),
            new GridCell(0, 1)
        };

        var routes = VoronoiTreeWalkPlanner.Plan(starts);

        Assert.Equal(new[] { starts[0] }, routes[0]);
    }
}
