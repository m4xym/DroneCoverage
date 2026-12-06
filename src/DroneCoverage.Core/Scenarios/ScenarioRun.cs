namespace DroneCoverage.Core;

public readonly record struct DroneFailure(int DroneNumber, int Tick);

public sealed class ScenarioRun
{
    private int nextFailure;
    public IReadOnlyList<DroneFailure> Failures { get; }
    private readonly bool enableRecovery;

    public FleetSimulation Fleet { get; }
    public bool FailureApplied => nextFailure > 0;
    public int? RecoveryStartTick { get; private set; }
    public int? CoveredAtRecoveryStart { get; private set; }
    public bool FailureMissed => Fleet.IsFinished && nextFailure < Failures.Count;

    public ScenarioRun(GridMap map, GridCell[][] routes, int failedDroneNumber,
        int? failureTick, bool enableRecovery)
        : this(map, routes, failedDroneNumber == 0 ? Array.Empty<int>() : new[] { failedDroneNumber },
            failureTick, enableRecovery)
    {
    }

    public ScenarioRun(GridMap map, GridCell[][] routes, IReadOnlyList<int> failedDroneNumbers,
        int? failureTick, bool enableRecovery)
        : this(map, routes, SharedSchedule(failedDroneNumbers, failureTick), enableRecovery)
    {
    }

    private static DroneFailure[] SharedSchedule(IReadOnlyList<int> numbers, int? tick)
    {
        if ((numbers.Count > 0) != tick.HasValue || tick is < 0)
            throw new ArgumentException("Specify a nonnegative failure tick for a scheduled failure.");
        return numbers.Select(n => new DroneFailure(n, tick.GetValueOrDefault())).ToArray();
    }

    public ScenarioRun(GridMap map, GridCell[][] routes, IReadOnlyList<DroneFailure> failures,
        bool enableRecovery)
    {
        Fleet = new FleetSimulation(map, routes);
        var seen = new HashSet<int>();
        foreach (var failure in failures)
        {
            if (failure.DroneNumber < 1 || failure.DroneNumber > Fleet.DroneCount)
                throw new ArgumentOutOfRangeException(nameof(failures),
                    $"Failed drone IDs must be between 1 and {Fleet.DroneCount}.");
            if (!seen.Add(failure.DroneNumber))
                throw new ArgumentException("Each failed drone ID must appear only once.");
            if (failure.Tick < 0)
                throw new ArgumentOutOfRangeException(nameof(failures), "Failure ticks must be nonnegative.");
        }

        Failures = Array.AsReadOnly(failures.OrderBy(f => f.Tick).ToArray());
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
        while (nextFailure < Failures.Count && Failures[nextFailure].Tick == Fleet.Tick)
        {
            Fleet.FailDrone(Failures[nextFailure].DroneNumber - 1);
            nextFailure++;
        }

        if (enableRecovery && Fleet.TryAssignRecovery())
        {
            RecoveryStartTick ??= Fleet.Tick;
            CoveredAtRecoveryStart ??= Fleet.CoveredCells;
        }
    }
}
