using FluentServices.Services;

namespace FluentServices.Settings;

/// <summary>Member names are the stored format.</summary>
public enum AppTheme
{
    /// <summary>Follow Windows.</summary>
    Default,
    Light,
    Dark
}

/// <summary>
/// The user's preferences, as an immutable snapshot. Read them from <see cref="ISettingsStore.Current"/>
/// and change them with <see cref="ISettingsStore.Update"/>. Property names are the stored format.
/// </summary>
public sealed record AppSettings
{
    public AppTheme Theme { get; init; }

    /// <summary>Pure black backgrounds; only applies while the app is dark.</summary>
    public bool IsOledMode { get; init; }
    public bool IsMicaEnabled { get; init; } = true;

    /// <summary>BCP-47 tag of the UI language; empty to follow Windows.</summary>
    public string Language { get; init; } = "";

    /// <summary>Ask before a service is stopped, restarted or disabled. With running services depending on it, the app asks in any case.</summary>
    public bool ConfirmStop { get; init; } = true;

    /// <summary>Tell when a pinned service stops by itself, and when it runs again.</summary>
    public bool ShowNotifications { get; init; } = true;

    /// <summary>Closing the window keeps the app running in the notification area.</summary>
    public bool EnableTrayIcon { get; init; } = true;
    public bool MinimizeToTray { get; init; }

    /// <summary>The user has been told once that a closed window lives on in the notification area.</summary>
    public bool HasSeenTrayHint { get; init; }

    public bool EnableLogging { get; init; } = true;
    public bool SeparateLogFiles { get; init; } = true;
    public bool SmoothScrolling { get; init; } = true;

    public int WindowWidth { get; init; } = DefaultWindowWidth;
    public int WindowHeight { get; init; } = DefaultWindowHeight;

    /// <summary>What the user chose last to see in the list: all services, or some of them.</summary>
    public ServiceView LastView { get; init; }

    /// <summary>App version whose release notes were last shown.</summary>
    public string LastSeenVersion { get; init; } = "";
    public bool HasCompletedOnboarding { get; init; }

    /// <summary>The pinned services, by <see cref="ServiceInfo.LastingName"/>.</summary>
    public ValueList<string> PinnedServices { get; init; } = [];

    public const int DefaultWindowWidth = 1200;
    public const int DefaultWindowHeight = 800;

    /// <summary>
    /// Brings values that a hand-edited or foreign file may hold back into what the app can work
    /// with. Called for everything that enters the store.
    /// </summary>
    internal AppSettings Normalized() => this with
    {
        Theme = Enum.IsDefined(Theme) ? Theme : AppTheme.Default,
        Language = Language?.Trim() ?? "",
        LastView = Enum.IsDefined(LastView) ? LastView : ServiceView.All,
        LastSeenVersion = LastSeenVersion ?? "",
        WindowWidth = WindowWidth >= 320 ? WindowWidth : DefaultWindowWidth,
        WindowHeight = WindowHeight >= 240 ? WindowHeight : DefaultWindowHeight,
        PinnedServices = Clean(PinnedServices)
    };

    private static ValueList<string> Clean(ValueList<string>? items) =>
        items is null
            ? []
            : items.Where(item => !string.IsNullOrWhiteSpace(item))
                   .Select(item => item.Trim())
                   .Distinct(StringComparer.OrdinalIgnoreCase)
                   .ToValueList();
}
