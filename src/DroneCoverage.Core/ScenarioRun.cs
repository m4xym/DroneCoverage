namespace DroneCoverage.Core;

public sealed class ScenarioRun
{
    private readonly int failedDroneNumber;
    private readonly int? failureTick;
    private readonly bool enableRecovery;

    public FleetSimulation Fleet { get; }
    public bool FailureApplied { get; private set; }
    public int? RecoveryStartTick { get; private set; }
    public int? CoveredAtRecoveryStart { get; private set; }
    public bool FailureMissed => Fleet.IsFinished && failureTick.HasValue && !FailureApplied;

    public ScenarioRun(GridMap map, GridCell[][] routes, int failedDroneNumber,
        int? failureTick, bool enableRecovery)
    {
        Fleet = new FleetSimulation(map, routes);
        if (failedDroneNumber < 0 || failedDroneNumber > Fleet.DroneCount)
            throw new ArgumentOutOfRangeException(nameof(failedDroneNumber));
        if ((failedDroneNumber != 0) != failureTick.HasValue || failureTick is < 0)
            throw new ArgumentException("Specify a nonnegative failure tick for a scheduled failure.");

        this.failedDroneNumber = failedDroneNumber;
        this.failureTick = failureTick;
        this.enableRecovery = enableRecovery;
        ProcessEvents();
    }

    public bool Advance()
    {
        if (!Fleet.Advance())
            return false;

        ProcessEvents();
        return true;
    }

    private void ProcessEvents()
    {
        if (failureTick == Fleet.Tick)
        {
            Fleet.FailDrone(failedDroneNumber - 1);
            FailureApplied = true;
        }

        if (enableRecovery && Fleet.IsFinished && Fleet.TryAssignRecovery())
        {
            RecoveryStartTick ??= Fleet.Tick;
            CoveredAtRecoveryStart ??= Fleet.CoveredCells;
        }
    }
}
