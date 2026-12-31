using FluentServices.Notifications;
using FluentServices.Settings;

namespace FluentServices.Services;

/// <summary>
/// The services the user pinned: the few out of some three hundred that matter to them. The app
/// keeps an eye on these for as long as it runs. It tells when one of them stops without the user
/// having stopped it here, and when it runs again.
/// </summary>
public sealed class PinnedServices : IDisposable
{
    private enum Watch
    {
        /// <summary>It ran when it was looked at last.</summary>
        Running,

        /// <summary>It was found stopped, for the first time. Something may be restarting it, and then there is nothing to tell.</summary>
        JustStopped,

        /// <summary>The user has been told that it stopped.</summary>
        Reported
    }

    private readonly ISettingsStore _settings;
    private readonly ServiceCatalog _catalog;
    private readonly IServiceCommands _commands;
    private readonly INotifier _notifier;

    // By name. A service that was stopped all along, or by the user, is not in here. Only used while the catalog looks.
    private readonly Dictionary<string, Watch> _watched = new(StringComparer.OrdinalIgnoreCase);

    private readonly object _gate = new();
    private volatile ValueList<ServiceInfo> _services = [];

    public PinnedServices(ISettingsStore settings, ServiceCatalog catalog, IServiceCommands commands, INotifier notifier)
    {
        _settings = settings;
        _catalog = catalog;
        _commands = commands;
        _notifier = notifier;
        _settings.Changed += OnSettingsChanged;
        _catalog.Looked += OnLooked;
    }

    /// <summary>Raised after <see cref="Services"/> changed, on whichever thread noticed.</summary>
    public event EventHandler? Changed;

    /// <summary>The pinned services there are on this computer, in the order of the names people know them by.</summary>
    public IReadOnlyList<ServiceInfo> Services => _services;

    /// <summary>
    /// The pinned services that start with Windows and are stopped all the same. One that is only
    /// started when it is needed, or switched off for good, is nothing to worry about.
    /// </summary>
    public IReadOnlyList<ServiceInfo> NotRunning => [.. _services.Where(service => service.ShouldBeRunning)];

    public bool IsPinned(ServiceInfo service) =>
        _settings.Current.PinnedServices.Contains(service.LastingName, StringComparer.OrdinalIgnoreCase);

    /// <summary>Pins the services or takes the pins off them, all in one change of the settings: every such change has all rows look for their pin again.</summary>
    public void SetPinned(IEnumerable<ServiceInfo> services, bool pinned)
    {
        string[] names = [.. services.Select(service => service.LastingName)];
        _settings.Update(settings =>
        {
            IEnumerable<string> others = settings.PinnedServices.Except(names, StringComparer.OrdinalIgnoreCase);
            return settings with { PinnedServices = (pinned ? others.Union(names, StringComparer.OrdinalIgnoreCase) : others).ToValueList() };
        });
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _catalog.Looked -= OnLooked;
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs change)
    {
        if (!Equals(change.Previous.PinnedServices, change.Current.PinnedServices)) Refresh();
    }

    // Also when nothing changed since the last look: a service that stays stopped is what this waits for.
    private void OnLooked(object? sender, EventArgs e)
    {
        Refresh();
        KeepAnEyeOn(_services);
    }

    private void Refresh()
    {
        lock (_gate)
        {
            ValueList<ServiceInfo> pinned = _catalog.Services.Values.Where(IsPinned)
                .OrderBy(service => service.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToValueList();
            if (pinned.Equals(_services)) return;
            _services = pinned;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void KeepAnEyeOn(IReadOnlyList<ServiceInfo> pinned)
    {
        foreach (string gone in _watched.Keys.Except(pinned.Select(service => service.Name), StringComparer.OrdinalIgnoreCase).ToList()) _watched.Remove(gone);

        foreach (ServiceInfo service in pinned)
        {
            Watch? seen = _watched.TryGetValue(service.Name, out Watch watch) ? watch : null;
            if (seen == Watch.Reported)
            {
                // On its way up it may still fail.
                if (service.State != ServiceState.Running) continue;
                _watched[service.Name] = Watch.Running;
                _notifier.PinnedServiceRunsAgain(service.DisplayName);
            }
            else if (service.State is ServiceState.Stopping or ServiceState.Stopped && _commands.IsBusyWith(service.Name))
            {
                // Most likely the user's own doing, or on account of it.
                _watched.Remove(service.Name);
            }
            else if (service.State != ServiceState.Stopped)
            {
                // One that was stopped here can still be on its way down after the app has given up waiting for it.
                if (service.State != ServiceState.Stopping || seen is not null) _watched[service.Name] = Watch.Running;
            }
            else if (seen == Watch.Running)
            {
                _watched[service.Name] = Watch.JustStopped;
            }
            else if (seen == Watch.JustStopped)
            {
                _watched[service.Name] = Watch.Reported;
                _notifier.PinnedServiceStopped(service.DisplayName);
            }
        }
    }
}
