namespace FluentServices.Services;

/// <summary>What a service is doing. The numbers are the ones Windows reports.</summary>
public enum ServiceState
{
    /// <summary>A state this app has never heard of.</summary>
    Unknown = 0,
    Stopped = 1,
    Starting = 2,
    Stopping = 3,
    Running = 4,
    Resuming = 5,
    Pausing = 6,
    Paused = 7
}

public static class ServiceStates
{
    /// <summary>True while the service is on its way from one state to another.</summary>
    public static bool IsPending(this ServiceState state) =>
        state is ServiceState.Starting or ServiceState.Stopping or ServiceState.Resuming or ServiceState.Pausing;
}
