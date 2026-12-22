namespace FluentServices.Notifications;

/// <summary>
/// Desktop notifications. Implementations respect the user's notification settings and never
/// throw: a notification that cannot be shown must not change the outcome of what it reports.
/// </summary>
public interface INotifier
{
    /// <summary>A pinned service stopped, and it was not the user who stopped it in this app.</summary>
    /// <param name="service">The name people know it by.</param>
    void PinnedServiceStopped(string service);

    /// <summary>A pinned service that was reported as stopped is running again.</summary>
    void PinnedServiceRunsAgain(string service);

    /// <summary>The window was hidden to the notification area and the app keeps running.</summary>
    void HiddenToTray();
}
