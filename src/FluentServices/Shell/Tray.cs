using FluentServices.Localization;
using FluentServices.NotificationArea;
using FluentServices.Services;
using FluentServices.Settings;
using FluentServices.ViewModels;

namespace FluentServices.Shell;

/// <summary>
/// The app in the notification area, for as long as the setting for it is on: an icon that shows
/// how many pinned services are not running that should be, brings hidden windows back, and starts
/// and stops the pinned services without a window.
/// </summary>
internal sealed class Tray(WindowManager windows, ISettingsStore settings, PinnedServices pinned, IServiceCommands commands, IUiThread ui) : IDisposable
{
    private static readonly string IconFile = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");

    private TrayIcon? _icon;

    // What the icon was last drawn with, to draw it anew only for another number.
    private int _shownNumber;

    /// <summary>Call on the UI thread.</summary>
    public void Start()
    {
        settings.Changed += OnSettingsChanged;
        pinned.Changed += OnPinnedChanged;
        Apply();
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs change)
    {
        if (change.Previous.EnableTrayIcon != change.Current.EnableTrayIcon || change.Previous.Language != change.Current.Language) ui.Post(Apply);
    }

    // Reported on whatever thread noticed the change.
    private void OnPinnedChanged(object? sender, EventArgs e) => ui.Post(() =>
    {
        if (_icon is null) return;
        if (_shownNumber != pinned.NotRunning.Count) Redraw();
        _icon.SetTooltip(Tooltip());
    });

    private void Apply()
    {
        if (!settings.Current.EnableTrayIcon)
        {
            Remove();
            // Without the icon there would be no way to get a hidden window back.
            windows.ShowAllHidden();
            return;
        }

        if (_icon is null)
        {
            var icon = new TrayIcon();
            icon.Clicked += windows.ShowLastHidden;
            icon.MenuRequested += () => icon.ShowMenu(BuildMenu());
            icon.EndRequested += windows.CloseAll;
            icon.DpiChanged += () =>
            {
                Serilog.Log.Information("The notification area icon is drawn anew for a display of {Dpi} DPI", icon.Dpi);
                Redraw();
            };
            _icon = icon;
            Redraw();
            icon.Show();
        }
        _icon.SetTooltip(Tooltip());
    }

    /// <summary>The app's name and, on a line of its own, which pinned services are not running. Windows shows at most 127 characters of it.</summary>
    private string Tooltip()
    {
        string app = Loc.Get("App.WindowTitle");
        IReadOnlyList<ServiceInfo> notRunning = pinned.NotRunning;
        return notRunning.Count == 0 ? app : app + "\n" + Loc.Format("Tray.NotRunningFormat", Loc.List(notRunning.Select(service => service.DisplayName)));
    }

    private List<TrayMenuItem> BuildMenu()
    {
        var items = new List<TrayMenuItem>();
        foreach (WindowManager.HiddenWindow window in windows.HiddenWindows)
        {
            items.Add(new(Loc.Format("Tray.ShowWindowFormat", window.Title), window.Show));
            items.Add(new(Loc.Format("Tray.CloseWindowFormat", window.Title), window.Close));
        }
        if (items.Count == 0) items.Add(new(Loc.Get("Tray.Open"), windows.ShowMainWindow));

        items.Add(TrayMenuItem.Separator);
        if (pinned.Services.Count == 0) items.Add(new(Loc.Get("Tray.NothingPinned")));
        else items.AddRange(pinned.Services.Select(ServiceItem));
        items.Add(TrayMenuItem.Separator);
        items.Add(new(Loc.Get("Tray.NewWindow"), windows.OpenWindow));
        items.Add(TrayMenuItem.Separator);
        items.Add(new(Loc.Get("Tray.ExitAll"), windows.CloseAll));
        return items;
    }

    /// <summary>A pinned service with what it is doing, and in a submenu what can be done with it.</summary>
    private TrayMenuItem ServiceItem(ServiceInfo service)
    {
        // The row knows what a service can be asked for in the state it is in.
        var row = new ServiceRow(service);
        var actions = new List<TrayMenuItem>();
        if (row.CanStart) actions.Add(new(Loc.Get("Service.Start"), () => Run(ServiceVerb.Start, service)));
        if (row.CanResume) actions.Add(new(Loc.Get("Service.Resume"), () => Run(ServiceVerb.Resume, service)));
        if (row.CanStop) actions.Add(new(Loc.Get("Service.Stop"), () => Run(ServiceVerb.Stop, service)));
        if (row.CanRestart) actions.Add(new(Loc.Get("Service.Restart"), () => Run(ServiceVerb.Restart, service)));
        if (actions.Count > 0) actions.Add(TrayMenuItem.Separator);
        actions.Add(new(Loc.Get("Tray.ShowInList"), () => ShowInList(service)));
        return new(Loc.Format("Text.DetailFormat", service.DisplayName, row.StateText), Children: actions);
    }

    private void ShowInList(ServiceInfo service)
    {
        windows.ShowMainWindow();
        windows.MainShell?.ShowService(service.Name);
    }

    private async void Run(ServiceVerb verb, ServiceInfo service)
    {
        // Stopping may take other services along, or be something to ask about first. The menu
        // cannot ask; the window can, and does it the way it always does.
        if (verb is ServiceVerb.Stop or ServiceVerb.Restart)
        {
            windows.ShowMainWindow();
            if (windows.MainShell is { } window) await window.RunAsync(verb, service.Name);
            return;
        }

        CommandOutcome outcome = await commands.ExecuteAsync(new ServiceCommand(verb, [service.Name]));
        if (outcome.Failures.Count == 0) return;

        // The error the service ended with is in what it is now, not in what the menu was made from.
        ServiceInfo now = pinned.Services.FirstOrDefault(other => other.Name == service.Name) ?? service;
        windows.ShowMainWindow();
        if (windows.MainShell is { } shell)
            await shell.ShowErrorAsync(ServiceText.Failure(service.DisplayName, verb, outcome.Failures[0].Code, now.Status, isElevated: true));
    }

    private void Redraw()
    {
        if (_icon is null) return;
        try
        {
            _shownNumber = pinned.NotRunning.Count;
            _icon.SetIcon(TrayIconImage.Create(IconFile, TrayIconImage.SizeAt(_icon.Dpi), _shownNumber));
        }
        // A missing or locked icon file, one the user may not read, one that is not an icon, and
        // what GDI+ reports: the icon then keeps its last drawing, or has none, and the app runs on.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.ExternalException)
        {
            Serilog.Log.Warning(ex, "The notification area icon could not be drawn");
        }
    }

    private void Remove()
    {
        _icon?.Dispose();
        _icon = null;
    }

    public void Dispose()
    {
        settings.Changed -= OnSettingsChanged;
        pinned.Changed -= OnPinnedChanged;
        Remove();
    }
}
