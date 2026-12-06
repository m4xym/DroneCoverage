namespace DroneCoverage.Core.Tests;

public class FleetSimulationTests
{
    [Fact]
    public void ExistingPlannersReproduceTheirBaselineMeasurements()
    {
        var starts = new[]
        {
            new GridCell(0, 0), new GridCell(9, 0), new GridCell(0, 9)
        };

        var cases = new[]
        {
            (Routes: RowBandPlanner.Plan(3), Tick: 39, Moves: 97),
            (Routes: ContiguousSweepPlanner.Plan(3), Tick: 33, Moves: 97),
            (Routes: VoronoiTreeWalkPlanner.Plan(starts), Tick: 78, Moves: 194)
        };

        foreach (var scenario in cases)
        {
            var sim = new FleetSimulation(scenario.Routes);
            Assert.Equal(3, sim.CoveredCells);
            Assert.Equal(0, sim.TotalMoves);

            while (sim.Advance()) { }

            Assert.Equal(100, sim.CoveredCells);
            Assert.Equal(scenario.Tick, sim.Tick);
            Assert.Equal(scenario.Moves, sim.TotalMoves);
            Assert.NotNull(sim.FullCoverageTick);
        }
    }

    [Fact]
    public void RecoveryCoversTheMissingCellsWithoutMovingTheFailedDrone()
    {
        var sim = new FleetSimulation(ContiguousSweepPlanner.Plan(3));

        for (int i = 0; i < 10; i++)
            Assert.True(sim.Advance());

        const int failedDrone = 1; // Drone2 in Godot
        sim.FailDrone(failedDrone);
        var stoppedAt = sim.Position(failedDrone);

        while (sim.Advance()) { }

        Assert.Equal(33, sim.Tick);
        Assert.Equal(75, sim.TotalMoves);
        Assert.Equal(78, sim.CoveredCells);
        Assert.Null(sim.FullCoverageTick);

        Assert.True(sim.TryAssignRecovery());
        Assert.Equal(78, sim.CoveredCells);

        while (!sim.IsFinished)
        {
            var before = Enumerable.Range(0, sim.DroneCount)
                .Select(sim.Position).ToArray();

            Assert.True(sim.Advance());
            Assert.Equal(stoppedAt, sim.Position(failedDrone));

            int distanceMoved = 0;
            for (int i = 0; i < sim.DroneCount; i++)
            {
                var after = sim.Position(i);
                distanceMoved += Math.Abs(after.Column - before[i].Column)
                               + Math.Abs(after.Row - before[i].Row);
            }

            Assert.Equal(1, distanceMoved);
        }

        Assert.Equal(100, sim.CoveredCells);
        Assert.Equal((int?)sim.Tick, sim.FullCoverageTick);
        Assert.False(sim.TryAssignRecovery());
    }

    [Fact]
    public void AFailedSoloDroneCannotRecoverItsOwnRoute()
    {
        var sim = new FleetSimulation(ContiguousSweepPlanner.Plan(1));
        sim.FailDrone(0);

        Assert.False(sim.Advance());
        Assert.False(sim.TryAssignRecovery());
        Assert.Equal(0, sim.Tick);
        Assert.Equal(1, sim.CoveredCells);
    }
}
