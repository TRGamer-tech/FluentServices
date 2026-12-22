namespace FluentServices.Services;

/// <summary>What Windows does when a service ends without having been asked to. The numbers are Windows' own.</summary>
public enum RecoveryAction
{
    Nothing = 0,
    RestartService = 1,
    RestartComputer = 2,
    RunProgram = 3,

    /// <summary>Restart the service in a process of its own. Some services of Windows are set up so; Windows' console does not know it.</summary>
    RestartInOwnProcess = 4
}

/// <param name="Delay">How long Windows waits before it acts.</param>
public sealed record RecoveryStep(RecoveryAction Action, TimeSpan Delay);

/// <summary>What Windows does after the first, the second and every later failure of a service.</summary>
public sealed record RecoverySettings
{
    /// <summary>One step per failure. After the last one, it is repeated for every further failure. Without any, Windows does nothing.</summary>
    public ValueList<RecoveryStep> Steps { get; init; } = [];

    /// <summary>After how long without a failure Windows starts counting anew; null for never.</summary>
    public TimeSpan? ForgetAfter { get; init; } = TimeSpan.Zero;

    /// <summary>The command line for <see cref="RecoveryAction.RunProgram"/>.</summary>
    public string Program { get; init; } = "";

    /// <summary>Also when the service ends properly but reports an error, not only when its process crashes.</summary>
    public bool AlsoAfterErrors { get; init; }

    /// <summary>What happens after failure number <paramref name="failure"/>, counted from 1.</summary>
    public RecoveryAction ActionAfter(int failure) => StepAfter(failure).Action;

    public RecoveryStep StepAfter(int failure) =>
        Steps.Count == 0 ? new RecoveryStep(RecoveryAction.Nothing, TimeSpan.Zero) : Steps[Math.Min(failure, Steps.Count) - 1];

    public bool Uses(RecoveryAction action) => Steps.Any(step => step.Action == action);

    /// <summary>Setting a restart of the service takes the right to start it, on top of the right to change it.</summary>
    public bool RestartsService => Uses(RecoveryAction.RestartService) || Uses(RecoveryAction.RestartInOwnProcess);
}
