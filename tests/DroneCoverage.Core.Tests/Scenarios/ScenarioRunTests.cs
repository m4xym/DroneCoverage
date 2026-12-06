namespace DroneCoverage.Core.Tests;

public class ScenarioRunTests
{
    private static GridCell[] Row(params int[] columns) =>
        columns.Select(x => new GridCell(x, 0)).ToArray();

    [Fact]
    public void AFailedRecoveryHelperHandsItsRemainingRouteToTheNextHelper()
    {
        var run = new ScenarioRun(new GridMap(7, 1),
            [Row(0, 1, 2, 3, 4), Row(1), Row(6, 5)],
            [new DroneFailure(2, 1), new DroneFailure(1, 0)], true);

        Assert.Equal(0, run.RecoveryStartTick);
        Assert.True(run.Fleet.IsFailed(0));
        Assert.False(run.Fleet.IsFailed(1));
        run.Advance();
        Assert.True(run.Fleet.IsFailed(1));
        Assert.Equal(new GridCell(2, 0), run.Fleet.Position(1));
        run.Advance();
        Assert.Equal(new GridCell(4, 0), run.Fleet.Position(2));
        while (run.Advance()) { }
        Assert.Equal(7, run.Fleet.CoveredCells);
        Assert.False(run.FailureMissed);
    }

    [Fact]
    public void CompletedRunCanHaveBothAppliedAndMissedFailures()
    {
        var run = new ScenarioRun(new GridMap(3, 1), [Row(0), Row(2, 1)],
            [new DroneFailure(2, 50), new DroneFailure(1, 0)], false);
        while (run.Advance()) { }
        Assert.True(run.FailureApplied);
        Assert.True(run.FailureMissed);
        Assert.Equal(1, run.Fleet.Tick);
        Assert.False(run.Fleet.IsFailed(1));
    }

    [Fact]
    public void NearestIdleHelperStartsAtFailureTickWhileAnotherDroneSurveys()
    {
        var run = new ScenarioRun(new GridMap(10, 1),
            [Row(0), Row(5), Row(7, 6, 5), Row(9, 8, 9, 8)], new[] { 3 }, 0, true);

        Assert.Equal(0, run.RecoveryStartTick);
        Assert.True(run.Advance());
        Assert.Equal(new GridCell(6, 0), run.Fleet.Position(1));
        Assert.Equal(new GridCell(0, 0), run.Fleet.Position(0));
        Assert.Equal(new GridCell(7, 0), run.Fleet.Position(2));
        Assert.Equal(new GridCell(8, 0), run.Fleet.Position(3));
    }

    [Fact]
    public void FirstFinisherTakesOverWhileLongerRouteIsStillActive()
    {
        var run = new ScenarioRun(new GridMap(8, 1),
            [Row(0, 1, 2), Row(4, 3, 2), Row(7, 6, 5, 6, 7)], new[] { 2 }, 0, true);
        Assert.Null(run.RecoveryStartTick);
        run.Advance();
        Assert.Null(run.RecoveryStartTick);
        run.Advance();
        Assert.Equal(2, run.RecoveryStartTick);
        run.Advance();
        Assert.Equal(new GridCell(3, 0), run.Fleet.Position(0));
        Assert.Equal(new GridCell(6, 0), run.Fleet.Position(2));
        Assert.Equal(8, run.Fleet.CoveredCells);
    }

    [Fact]
    public void SimultaneousFailuresReceiveDistinctIdleHelpers()
    {
        var run = new ScenarioRun(new GridMap(6, 1),
            [Row(0), Row(5), Row(2, 1), Row(3, 4)], new[] { 3, 4 }, 0, true);
        run.Advance();
        Assert.Equal(new GridCell(1, 0), run.Fleet.Position(0));
        Assert.Equal(new GridCell(4, 0), run.Fleet.Position(1));
        Assert.True(run.Fleet.IsFinished);
        Assert.Equal(6, run.Fleet.CoveredCells);
    }

    [Fact]
    public void HealthyRoutesKeepTheirScheduledCells()
    {
        var run = new ScenarioRun(new GridMap(4, 1),
            [Row(0), Row(3, 2, 1), Row(0, 1, 2)], new[] { 2 }, 0, true);
        while (run.Advance()) { }
        Assert.Null(run.RecoveryStartTick);
        Assert.Equal(2, run.Fleet.TotalMoves);
    }

    [Fact]
    public void EntireFleetCanFailAndDuplicateIdsAreRejected()
    {
        var map = new GridMap(4, 1);
        GridCell[][] routes = [Row(0, 1), Row(3, 2)];
        var run = new ScenarioRun(map, routes, new[] { 1, 2 }, 0, true);
        Assert.True(run.FailureApplied);
        Assert.False(run.Advance());
        Assert.Null(run.RecoveryStartTick);
        Assert.Throws<ArgumentException>(() => new ScenarioRun(map, routes, new[] { 2, 2 }, 0, true));
    }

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
