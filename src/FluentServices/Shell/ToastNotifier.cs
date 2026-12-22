using FluentServices.Localization;
using FluentServices.Notifications;
using FluentServices.Settings;
using Microsoft.Toolkit.Uwp.Notifications;

namespace FluentServices.Shell;

/// <summary>
/// Shows the app's notifications as Windows toasts. This goes through the Windows Community
/// Toolkit rather than the Windows App SDK, whose notifications do not work in an elevated
/// process, which this app may be.
/// </summary>
internal sealed class ToastNotifier(ISettingsStore settings) : INotifier
{
    /// <summary>The user clicked one of the notifications. Raised on a thread of the notification platform.</summary>
    public event Action? Activated;

    public void Start() => ToastNotificationManagerCompat.OnActivated += _ => Activated?.Invoke();

    /// <summary>Removes what showing notifications registered in Windows for this app. For the uninstaller.</summary>
    public static void RemoveRegistration() => ToastNotificationManagerCompat.Uninstall();

    public void PinnedServiceStopped(string service) => Show(Loc.Format("Toast.ServiceStopped.Title", service), Loc.Get("Toast.ServiceStopped.Body"));

    public void PinnedServiceRunsAgain(string service) => Show(Loc.Format("Toast.ServiceRunsAgain.Title", service), Loc.Get("Toast.ServiceRunsAgain.Body"));

    // Shown even with notifications switched off: it is told once, and it explains where the app went.
    public void HiddenToTray() => Show(Loc.Get("Toast.HiddenToTray.Title"), Loc.Get("Toast.HiddenToTray.Body"), evenIfSwitchedOff: true);

    private void Show(string title, string text, bool evenIfSwitchedOff = false)
    {
        if (!settings.Current.ShowNotifications && !evenIfSwitchedOff) return;
        try
        {
            new ToastContentBuilder().AddText(title).AddText(text).Show();
        }
        catch (Exception ex)
        {
            // Whether a notification can be shown depends on Windows settings and services this
            // app does not control, and what it reports has happened either way.
            Serilog.Log.Warning(ex, "The notification '{Title}' could not be shown", title);
        }
    }
}
