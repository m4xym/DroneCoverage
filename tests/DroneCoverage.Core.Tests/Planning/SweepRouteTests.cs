namespace DroneCoverage.Core.Tests;

public class SweepRouteTests
{
    [Fact]
    public void VisitsAll100CellsExactlyOnce()
    {
        var route = SweepRoute.Generate().ToArray();

        Assert.Equal(100, route.Length);
        Assert.Equal(100, route.Distinct().Count());

        Assert.All(route, cell =>
        {
            Assert.InRange(cell.Column, 0, 9);
            Assert.InRange(cell.Row, 0, 9);
        });
    }

    [Fact]
    public void EveryMoveCrossesOneSharedEdge()
    {
        var route = SweepRoute.Generate().ToArray();

        for (int i = 1; i < route.Length; i++)
        {
            var previous = route[i - 1];
            var current = route[i];

            int distance = Math.Abs(current.Column - previous.Column)
                         + Math.Abs(current.Row - previous.Row);

            Assert.Equal(1, distance);
        }
    }

    [Fact]
    public void SweepsEachRowInAlternatingDirections()
    {
        var route = SweepRoute.Generate().ToArray();

        for (int row = 0; row < 10; row++)
        {
            int firstColumn = row % 2 == 0 ? 0 : 9;
            int lastColumn = 9 - firstColumn;

            Assert.Equal(new GridCell(firstColumn, row), route[row * 10]);
            Assert.Equal(new GridCell(lastColumn, row), route[row * 10 + 9]);
        }
    }

    [Fact]
    public void TwoBandsDivideTheFieldEvenlyWithoutOverlap()
    {
        var upper = SweepRoute.Generate(0, 5).ToArray();
        var lower = SweepRoute.Generate(5, 5).ToArray();

        Assert.Equal(50, upper.Length);
        Assert.Equal(50, lower.Length);
        Assert.All(upper, cell => Assert.InRange(cell.Row, 0, 4));
        Assert.All(lower, cell => Assert.InRange(cell.Row, 5, 9));
        Assert.Empty(upper.Intersect(lower));

        var combined = upper.Concat(lower).ToHashSet();
        Assert.True(combined.SetEquals(SweepRoute.Generate()));
    }

    [Fact]
    public void SecondBandStartsAtItsOwnLeftEdgeAndTurnsAtTheRightEdge()
    {
        var route = SweepRoute.Generate(5, 5).ToArray();

        Assert.Equal(new GridCell(0, 5), route[0]);
        Assert.Equal(new GridCell(9, 5), route[9]);
        Assert.Equal(new GridCell(9, 6), route[10]);
        Assert.Equal(new GridCell(8, 6), route[11]);
    }
}
