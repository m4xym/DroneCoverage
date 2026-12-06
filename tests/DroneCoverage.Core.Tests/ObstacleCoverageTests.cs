namespace DroneCoverage.Core.Tests;

public class ObstacleCoverageTests
{
    [Fact]
    public void SingleDroneCoversBothSidesThroughTheOnlyGap()
    {
        var gap = new GridCell(9, 8);
        var wall = Enumerable.Range(0, 12)
            .Where(row => row != gap.Row)
            .Select(row => new GridCell(9, row));

        var map = new GridMap(20, 12, wall);
        var start = new GridCell(0, 0);
        var routes = ObstacleCoveragePlanner.Plan(map, new[] { start });
        var route = Assert.Single(routes);

        Assert.Equal(229, map.TraversableCellCount);
        Assert.Equal(start, route[0]);
        Assert.Equal(start, route[^1]);
        Assert.Contains(gap, route);
        Assert.True(map.TraversableCells().ToHashSet().SetEquals(route));

        for (int i = 1; i < route.Length; i++)
            Assert.Contains(route[i], map.Neighbors(route[i - 1]));

        var sim = new FleetSimulation(map, routes);
        while (sim.Advance()) { }

        Assert.Equal(229, sim.CoveredCells);
        Assert.Equal(456, sim.TotalMoves);
        Assert.Equal(456, sim.Tick);
    }

    [Fact]
    public void TwoDronesOwnDisjointTerritoriesAndEarlierStartWinsTies()
    {
        var map = new GridMap(5, 1);
        var starts = new[] { new GridCell(0, 0), new GridCell(4, 0) };

        var routes = ObstacleCoveragePlanner.Plan(map, starts);
        var first = routes[0].ToHashSet();
        var second = routes[1].ToHashSet();

        Assert.Contains(new GridCell(2, 0), first);
        Assert.Empty(first.Intersect(second));
        Assert.Equal(5, first.Count + second.Count);
    }

    [Fact]
    public void SealedRegionRequiresAStartOnItsSide()
    {
        var wall = Enumerable.Range(0, 3).Select(row => new GridCell(1, row));
        var map = new GridMap(3, 3, wall);

        var error = Assert.Throws<InvalidOperationException>(() =>
            ObstacleCoveragePlanner.Plan(map, new[] { new GridCell(0, 0) }));

        Assert.Contains("3 traversable cells", error.Message);

        var routes = ObstacleCoveragePlanner.Plan(
            map, new[] { new GridCell(0, 0), new GridCell(2, 0) });

        Assert.Equal(2, routes.Length);
    }

    [Fact]
    public void RecoveryTakesFourLegalMovesAroundAWall()
    {
        var start = new GridCell(0, 0);
        var target = new GridCell(2, 0);
        var map = new GridMap(3, 2, new[] { new GridCell(1, 0) });

        var initialRoute = new[]
        {
            new GridCell(2, 1),
            new GridCell(1, 1),
            new GridCell(0, 1),
            start
        };

        var sim = new FleetSimulation(map, new[] { initialRoute });
        while (sim.Advance()) { }

        Assert.Equal(4, sim.CoveredCells);
        Assert.True(sim.TryAssignRecovery());
        Assert.Equal(4, sim.CoveredCells);

        var expected = new[]
        {
            new GridCell(0, 1),
            new GridCell(1, 1),
            new GridCell(2, 1),
            target
        };

        foreach (var cell in expected)
        {
            Assert.True(sim.Advance());
            Assert.Equal(cell, sim.Position(0));
        }

        Assert.Equal(5, sim.CoveredCells);
        Assert.Equal(7, sim.TotalMoves);
        Assert.Equal((int?)7, sim.FullCoverageTick);
        Assert.True(sim.IsFinished);
    }

    [Fact]
    public void RecoveryStopsWhenRemainingCellsAreUnreachable()
    {
        var map = new GridMap(3, 1, new[] { new GridCell(1, 0) });
        var routes = new[] { new[] { new GridCell(0, 0) } };

        var sim = new FleetSimulation(map, routes);

        Assert.False(sim.TryAssignRecovery());
        Assert.Equal(1, sim.CoveredCells);
        Assert.Equal(2, sim.TargetCellCount);
        Assert.Null(sim.FullCoverageTick);
    }
}
