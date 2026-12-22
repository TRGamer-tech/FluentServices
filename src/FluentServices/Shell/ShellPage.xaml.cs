using System.ComponentModel;
using FluentServices.Localization;
using FluentServices.Services;
using FluentServices.Settings;
using FluentServices.ViewModels;
using FluentServices.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FluentServices.Shell;

/// <summary>The frame of a window: the navigation pane and the page shown next to it.</summary>
public sealed partial class ShellPage : Page, IShellNavigator
{
    // Tags of the pane's entries. The entries of the list carry the name of a ServiceView instead.
    private const string Services = "Services", Dashboard = "Dashboard", Settings = "Settings";

    public const string StartPage = Services;

    private readonly IServiceProvider _windowServices;
    private readonly ServicesViewModel _services;
    private readonly IDialogService _dialogs;
    private readonly IClipboard _clipboard;

    public ShellPage(IServiceProvider windowServices, ISettingsStore settings, ServicesViewModel services, IDialogService dialogs, IClipboard clipboard)
    {
        _windowServices = windowServices;
        _services = services;
        _dialogs = dialogs;
        _clipboard = clipboard;
        InitializeComponent();
        if (settings.Current.IsOledMode) UseBlackContentAreaInDarkTheme();

        services.PropertyChanged += Services_PropertyChanged;
        Loaded += async (_, _) => await windowServices.GetRequiredService<StartupFlow>().RunAsync();
    }

    /// <summary>The element that acts as the window's title bar.</summary>
    public UIElement TitleBarElement => TitleBar;

    /// <summary>The page that is showing, to be handed to <see cref="Navigate"/>.</summary>
    public string CurrentPage { get; private set; } = "";

    /// <summary>Shows a page and selects its entry in the pane. The list goes on showing the services it was about last.</summary>
    public void Navigate(string page)
    {
        string tag = page is Dashboard or Settings ? page : _services.View.ToString();
        NavView.SelectedItem = NavView.MenuItems.Concat(NavView.FooterMenuItems).OfType<NavigationViewItem>().First(item => (string)item.Tag == tag);
    }

    /// <param name="backdrop">One of the states in BackdropStates: Solid, Mica or Oled.</param>
    public void ShowBackdrop(string backdrop) => VisualStateManager.GoToState(this, backdrop, useTransitions: false);

    public void ShowService(string name)
    {
        // First, as it may change what the list is about, and the pane follows that.
        ServiceRow? row = _services.Reveal(name);
        Navigate(Services);
        if (row is not null) _windowServices.GetRequiredService<ServicesPage>().ScrollTo(row);
    }

    /// <summary>Has the list carry out a command for one service, with the questions it asks and what it has to say when that fails.</summary>
    public async Task RunAsync(ServiceVerb verb, string name)
    {
        ShowService(name);
        if (_services.Find(name) is { } row) await (verb == ServiceVerb.Restart ? _services.RestartCommand : _services.StopCommand).ExecuteAsync(row);
    }

    /// <summary>Tells the user in this window what went wrong elsewhere, e.g. in the notification area.</summary>
    public Task ShowErrorAsync(string message) => _dialogs.ShowErrorAsync(message);

    /// <summary>Shows what an unhandled exception said, once the dialog the window may be showing has closed.</summary>
    public Task ShowCrashReportAsync(string details)
    {
        var dialog = new ContentDialog
        {
            Title = Loc.Get("Dialog.Crash.Title"),
            PrimaryButtonText = Loc.Get("Dialog.Crash.Copy"),
            CloseButtonText = Loc.Get("Dialog.Common.Close"),
            Content = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = Loc.Get("Dialog.Crash.Message"), TextWrapping = TextWrapping.Wrap },
                    new ScrollViewer
                    {
                        MaxHeight = 320,
                        Content = new TextBlock
                        {
                            Text = details,
                            FontFamily = new FontFamily("Consolas"),
                            IsTextSelectionEnabled = true,
                            TextWrapping = TextWrapping.Wrap
                        }
                    }
                }
            }
        };
        // Should another program hold the clipboard, the report stays open to be copied again.
        dialog.PrimaryButtonClick += (_, args) => args.Cancel = !_clipboard.SetText(details);
        return _dialogs.ShowAsync(dialog);
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem { Tag: string tag }) return;

        if (Enum.TryParse(tag, out ServiceView view))
        {
            _services.View = view;
            Show(Services, typeof(ServicesPage), "View." + view);
        }
        else if (tag == Dashboard)
        {
            Show(Dashboard, typeof(DashboardPage), "Main.Nav.Dashboard");
        }
        else
        {
            Show(Settings, typeof(SettingsPage), "Main.Nav.Settings");
        }
    }

    // The list falls back to all services by itself, to show one that the others hide.
    private void Services_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ServicesViewModel.View) && CurrentPage == Services) Navigate(Services);
    }

    private void Show(string name, Type page, string titleKey)
    {
        NavView.Header = Loc.Get(titleKey);
        if (name == CurrentPage) return;

        PageHost.Content = BuildPage(page);
        CurrentPage = name;
    }

    private object BuildPage(Type page)
    {
        try
        {
            return _windowServices.GetRequiredService(page);
        }
        catch (Exception ex)
        {
            // Asked for through UI Automation, by a screen reader for instance, the failure goes
            // back to the caller as a bare error code and never reaches the app's crash handler.
            Serilog.Log.Error(ex, "{Page} could not be built", page.Name);
            throw;
        }
    }

    // The area next to the pane normally sits one layer above the window background. OLED mode
    // wants it black as well; overriding the brush for the dark theme only keeps the light theme
    // as it is. The control reads the brush when its template loads, so this has to happen first.
    private void UseBlackContentAreaInDarkTheme()
    {
        var dark = new ResourceDictionary { ["NavigationViewContentBackground"] = new SolidColorBrush(Colors.Black) };
        NavView.Resources.ThemeDictionaries["Dark"] = dark;
    }
}
