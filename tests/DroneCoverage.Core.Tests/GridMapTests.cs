namespace DroneCoverage.Core.Tests;

public class GridMapTests
{
    [Fact]
    public void RectangularMapCountsDistinctObstaclesAndClipsNeighbors()
    {
        var wall = new GridCell(1, 0);
        var map = new GridMap(4, 2, new[] { wall, wall });

        Assert.Equal(7, map.TraversableCellCount);
        Assert.Equal(7, map.TraversableCells().Count());
        Assert.True(map.Contains(new GridCell(3, 1)));
        Assert.False(map.Contains(new GridCell(1, 3)));
        Assert.False(map.IsTraversable(wall));

        Assert.Equal(
            new[] { new GridCell(0, 1) },
            map.Neighbors(new GridCell(0, 0)).ToArray());
    }

    [Fact]
    public void AllAnimatedPlannersCoverTheOpenRectangle()
    {
        var map = new GridMap(20, 12);
        var starts = new[]
        {
            new GridCell(0, 0),
            new GridCell(19, 0),
            new GridCell(0, 11)
        };

        var plans = new[]
        {
            RowBandPlanner.Plan(map, 3),
            ContiguousSweepPlanner.Plan(map, 3),
            VoronoiTreeWalkPlanner.Plan(map, starts)
        };

        foreach (var routes in plans)
        {
            var sim = new FleetSimulation(map, routes);
            while (sim.Advance()) { }

            Assert.Equal(240, sim.TargetCellCount);
            Assert.Equal(240, sim.CoveredCells);
            Assert.NotNull(sim.FullCoverageTick);
        }
    }

    [Fact]
    public void RecoveryFindsCellsBeyondTheDefaultField()
    {
        var map = new GridMap(12, 1);
        var route = SweepRoute.Generate(map).Take(10).ToArray();
        var sim = new FleetSimulation(map, new[] { route });

        while (sim.Advance()) { }
        Assert.Equal(10, sim.CoveredCells);
        Assert.Null(sim.FullCoverageTick);

        Assert.True(sim.TryAssignRecovery());
        while (sim.Advance()) { }

        Assert.Equal(12, sim.CoveredCells);
        Assert.Equal(new GridCell(11, 0), sim.Position(0));
        Assert.Equal((int?)11, sim.FullCoverageTick);
    }
}
