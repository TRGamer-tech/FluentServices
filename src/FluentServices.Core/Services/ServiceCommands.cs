using System.Collections.Immutable;
using FluentServices.ViewModels;

namespace FluentServices.Services;

/// <param name="Failures">The services that failed. One without a name stands for a failure about which nothing more is known.</param>
/// <param name="WasDeclined">The user said no when Windows asked for administrator rights, and at least a part of the command was not carried out for it.</param>
public sealed record CommandOutcome(IReadOnlyList<ServiceFailure> Failures, bool WasDeclined = false);

/// <summary>What pages and the notification area have done to services.</summary>
public interface IServiceCommands
{
    /// <summary>
    /// Carries out <paramref name="command"/> and completes when the services got to where they were to go. Asks
    /// for administrator rights only when Windows wants them. Failures come back as a result.
    /// </summary>
    Task<CommandOutcome> ExecuteAsync(ServiceCommand command);

    /// <summary>
    /// True while a command is under way that starts, stops or pauses the service, or one that it needs.
    /// When the service stops then, that is most likely the user's doing, or on account of it.
    /// </summary>
    bool IsBusyWith(string service);
}

public sealed class ServiceCommands(ServiceCommandRunner runner, IElevation elevation, IAppLifetime app, ServiceCatalog catalog) : IServiceCommands
{
    private ImmutableList<ServiceCommand> _underWay = [];

    public bool IsBusyWith(string service)
    {
        // Another startup type or recovery setting stops nothing.
        string[] named = [.. Volatile.Read(ref _underWay).Where(command => command.Verb != ServiceVerb.Configure).SelectMany(command => command.Services)];
        if (named.Length == 0) return false;

        // What this one needs, through others as well: it has to stop along with any of them.
        var needed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { service };
        var toFollow = new Queue<string>(needed);
        while (toFollow.TryDequeue(out string? name))
        {
            foreach (string next in catalog.Services.GetValueOrDefault(name)?.Configuration.DependsOn ?? [])
                if (needed.Add(next)) toFollow.Enqueue(next);
        }
        return needed.Overlaps(named);
    }

    public async Task<CommandOutcome> ExecuteAsync(ServiceCommand command)
    {
        Serilog.Log.Information("{Verb}: {Services}", command.Verb, command.Services);
        ImmutableInterlocked.Update(ref _underWay, commands => commands.Add(command));
        CommandOutcome outcome;
        try
        {
            outcome = await RunAsync(command);

            // Before the command counts as over, so that whoever watches the services takes the change for what it is.
            if (command.Verb == ServiceVerb.Configure) await catalog.ReloadAsync();
            else await catalog.LookAsync();
        }
        finally
        {
            ImmutableInterlocked.Update(ref _underWay, commands => commands.Remove(command));
        }

        foreach (ServiceFailure failure in outcome.Failures)
            Serilog.Log.Warning("{Verb} failed for {Service} with error {Code}", command.Verb, failure.Service, failure.Code);
        return outcome;
    }

    private async Task<CommandOutcome> RunAsync(ServiceCommand command)
    {
        // An administrator can allow somebody to control a service, and an app that already runs as
        // administrator need not ask. So it is tried first, and only what Windows refuses is asked for.
        IReadOnlyList<ServiceFailure> failures = await Task.Run(() =>
        {
            // The app may end while a service is being restarted, and a process ends without waiting for
            // its background threads, as those of the pool are: the service would stay stopped. The
            // pool makes the thread a background thread again after this.
            Thread.CurrentThread.IsBackground = false;
            return runner.Run(command);
        });
        string[] refused = [.. failures.Where(failure => failure.Code == ServiceErrors.AccessDenied).Select(failure => failure.Service)];
        if (refused.Length == 0 || app.IsElevated) return new CommandOutcome(failures);

        List<ServiceFailure> others = [.. failures.Where(failure => failure.Code != ServiceErrors.AccessDenied)];
        return await elevation.RunAsync(command with { Services = refused }) is { } stillFailing
            ? new CommandOutcome([.. others, .. stillFailing])
            : new CommandOutcome(others, WasDeclined: true);
    }
}
