namespace FluentServices.Services;

/// <summary>
/// What Windows answers for all services at once and within milliseconds: which ones there are and
/// what each of them is doing right now.
/// </summary>
/// <param name="Name">The name that identifies the service, e.g. "Spooler".</param>
/// <param name="DisplayName">The name people know it by, in the language of Windows, e.g. "Print Spooler".</param>
public sealed record ServiceStatus(string Name, string DisplayName, ServiceState State)
{
    /// <summary>The process the service runs in; 0 while it does not run.</summary>
    public int ProcessId { get; init; }

    /// <summary>Whether the service can be stopped right now. Some never can, and none can while its state is changing.</summary>
    public bool AcceptsStop { get; init; }

    /// <summary>Whether the service can be paused and resumed. Few can.</summary>
    public bool AcceptsPause { get; init; }

    /// <summary>The error the service last ended with; 0 for none. <see cref="ServiceErrors.OwnError"/> refers to <see cref="OwnExitCode"/>.</summary>
    public int ExitCode { get; init; }

    /// <summary>An error number only the makers of the service know the meaning of.</summary>
    public int OwnExitCode { get; init; }

    /// <summary>
    /// True for a service that nothing has tried to start yet while Windows itself has only just
    /// started. It may still get round to it: the delayed ones come minutes after all the others.
    /// </summary>
    public bool IsYetToStart { get; init; }

    /// <summary>
    /// True for the copy of a service that Windows makes for each user who signs in. Its name ends
    /// in an underscore and a number that is another one after the next sign-in.
    /// </summary>
    public bool IsPerUser { get; init; }

    /// <summary>Counts up while a service is on its way to another state, for as long as it gets on with it.</summary>
    public int Progress { get; init; }

    /// <summary>How long the service says its next step may take.</summary>
    public TimeSpan NextStepWithin { get; init; }
}
