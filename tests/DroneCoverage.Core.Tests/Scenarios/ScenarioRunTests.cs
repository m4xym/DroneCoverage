namespace DroneCoverage.Core.Tests;

public class ScenarioRunTests
{
    [Fact]
    public void FailureAfterCompletionIsReportedWithoutAdvancingTime()
    {
        var map = new GridMap(2, 1);
        var run = new ScenarioRun(map, RowBandPlanner.Plan(map, 1), 1, 2, true);
        Assert.True(run.Advance());
        Assert.False(run.Advance());
        Assert.True(run.FailureMissed);
        Assert.False(run.FailureApplied);
        Assert.Equal(1, run.Fleet.Tick);
        Assert.Null(run.RecoveryStartTick);
    }

    [Fact]
    public void SavedGroveRecoversAllTraversableCells()
    {
        var map = ScenarioMap.Create(20, 12, FieldLayout.WallWithGap,
            new HashSet<GridCell> { new(13, 3), new(14, 3), new(14, 4) });
        var routes = ObstacleCoveragePlanner.Plan(map, new GridCell[] { new(0, 0), new(19, 0) });
        var run = new ScenarioRun(map, routes, 2, 10, true);
        while (run.Advance()) { }
        Assert.True(run.FailureApplied);
        Assert.NotNull(run.RecoveryStartTick);
        Assert.Equal(226, run.Fleet.CoveredCells);
        Assert.Equal((int?)run.Fleet.Tick, run.Fleet.FullCoverageTick);
    }

    [Fact]
    public void TreeWalkPreservesNeighborAndBacktrackOrder()
    {
        var route = Assert.Single(VoronoiTreeWalkPlanner.Plan(
            new GridMap(2, 2), new GridCell[] { new(0, 0) }));
        Assert.Equal(new GridCell[]
        {
            new(0, 0), new(1, 0), new(1, 1), new(0, 1),
            new(1, 1), new(1, 0), new(0, 0)
        }, route);
    }

    [Fact]
    public void SingleDroneCompletesLargestInspectorField()
    {
        var route = Assert.Single(VoronoiTreeWalkPlanner.Plan(
            new GridMap(64, 64), new GridCell[] { new(0, 0) }));
        Assert.Equal(4096, route.Distinct().Count());
        Assert.Equal(8191, route.Length);
        Assert.Equal(route[0], route[^1]);
    }
}
