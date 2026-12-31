using FluentServices.Controls;
using FluentServices.Dialogs;
using FluentServices.Localization;
using FluentServices.Services;
using FluentServices.Shell;
using FluentServices.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace FluentServices.Views;

/// <summary>The list of services.</summary>
public sealed partial class ServicesPage : Page
{
    private readonly ServiceDetailsFactory _details;
    private readonly IDialogService _dialogs;
    private bool _dialogOpen;
    private ServiceRow? _menuRow;

    public ServicesPage(ServicesViewModel viewModel, ServiceDetailsFactory details, IDialogService dialogs)
    {
        ViewModel = viewModel;
        _details = details;
        _dialogs = dialogs;
        InitializeComponent();
        ViewModel.ListControl = new ListViewControl(ServiceList);

        var search = new KeyboardAccelerator { Key = Windows.System.VirtualKey.F, Modifiers = Windows.System.VirtualKeyModifiers.Control };
        search.Invoked += (_, args) => args.Handled = SearchBox.Focus(FocusState.Keyboard);
        KeyboardAccelerators.Add(search);
        KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
    }

    public ServicesViewModel ViewModel { get; }

    /// <summary>Selects a service of the list, brings it into view and gives it the keyboard, so that the keys of the list are for it.</summary>
    public void ScrollTo(ServiceRow row)
    {
        ServiceList.SelectedItem = row;

        // A list that has just been put on screen has no rows yet that it could scroll to.
        if (ServiceList.IsLoaded) Scroll();
        else ServiceList.Loaded += ScrollOnce;

        void ScrollOnce(object sender, RoutedEventArgs e)
        {
            ServiceList.Loaded -= ScrollOnce;
            Scroll();
        }

        void Scroll()
        {
            ServiceList.ScrollIntoView(row, ScrollIntoViewAlignment.Leading);
            if (_dialogs.IsDialogOpen) return;

            // Only the layout makes the row that can have the keyboard.
            ServiceList.UpdateLayout();
            (ServiceList.ContainerFromItem(row) as Control)?.Focus(FocusState.Programmatic);
        }
    }

    public static Visibility VisibleUnless(bool value) => value ? Visibility.Collapsed : Visibility.Visible;
    public static Visibility VisibleIfStopped(ServiceState state) => state == ServiceState.Stopped ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility VisibleUnlessStopped(ServiceState state) => state == ServiceState.Stopped ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>For x:Bind: a filled pin for a service that is pinned, so that not only the colour says so.</summary>
    public static string PinGlyph(bool isPinned) => isPinned ? "\uE842" : "\uE718";

    /// <summary>For x:Bind: without a text there is no tooltip. An empty text would show as an empty one.</summary>
    public static string? TooltipOf(string text) => text.Length > 0 ? text : null;

    /// <summary>For x:Bind: what a screen reader calls a control of a row, with the name of the service, e.g. "Start Print Spooler".</summary>
    public static string Named(string format, string service) => Loc.Format(format, service);

    /// <summary>For x:Bind: what a screen reader calls the list. It says what the heading of the page says.</summary>
    public static string NameOf(ServiceView view) => Loc.Get("View." + view);

    /// <summary>Shows the details of a service. What the user asks for in there is carried out once the dialog has closed.</summary>
    private async Task ShowDetailsAsync(ServiceRow row)
    {
        ServiceDetailsRequest request = ServiceDetailsRequest.None;
        await ShowDialogAsync(async () =>
        {
            using ServiceDetailsViewModel details = _details.Create(row);
            var dialog = new ServiceDetailsDialog(details);
            await _dialogs.ShowAsync(dialog);
            request = dialog.Request;
        });

        switch (request)
        {
            case ServiceDetailsRequest.Start: await ViewModel.StartCommand.ExecuteAsync(row); break;
            case ServiceDetailsRequest.Stop: await ViewModel.StopCommand.ExecuteAsync(row); break;
            case ServiceDetailsRequest.Restart: await ViewModel.RestartCommand.ExecuteAsync(row); break;
            case ServiceDetailsRequest.Pause: await ViewModel.PauseCommand.ExecuteAsync(row); break;
            case ServiceDetailsRequest.Resume: await ViewModel.ResumeCommand.ExecuteAsync(row); break;
            case ServiceDetailsRequest.Edit: await EditAsync(row); break;
        }
    }

    private Task EditAsync(ServiceRow row) => ShowDialogAsync(async () =>
    {
        if (await ViewModel.EditAsync(row) is { } editor) await _dialogs.ShowAsync(new ServiceEditorDialog(editor));
    });

    /// <summary>A second request, such as a shortcut pressed while a dialog is open, would only queue up behind the first; it is passed over.</summary>
    private async Task ShowDialogAsync(Func<Task> show)
    {
        if (_dialogOpen) return;
        _dialogOpen = true;
        try
        {
            await show();
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private static ServiceRow RowOf(object sender) => (ServiceRow)((FrameworkElement)sender).DataContext;

    private void RowMenu_Opening(object? sender, object e)
    {
        _menuRow = (RowMenu.Target as FrameworkElement)?.DataContext as ServiceRow;
        if (_menuRow is not { } row) return;

        RowStartItem.IsEnabled = row.CanStart;
        RowStopItem.IsEnabled = row.CanStop;
        RowRestartItem.IsEnabled = row.CanRestart;
        // Few services can be paused; for the others the menu does not get longer.
        RowPauseItem.Visibility = row.CanPause ? Visibility.Visible : Visibility.Collapsed;
        RowResumeItem.Visibility = row.CanResume ? Visibility.Visible : Visibility.Collapsed;
        RowStartupMenu.IsEnabled = !row.IsBusy;
        foreach (RadioMenuFlyoutItem item in RowStartupMenu.Items.Cast<RadioMenuFlyoutItem>()) item.IsChecked = StartupOf(item) == row.Info.Startup;
        RowPinItem.Text = Loc.Get(row.IsPinned ? "Service.Unpin" : "Service.Pin");
    }

    // The menu hangs on what a row shows, where the mouse finds it. The menu key asks the row itself, which is around that.
    private void ServiceList_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (args.OriginalSource is not ListViewItem { ContentTemplateRoot: FrameworkElement row }) return;
        args.Handled = true;
        RowMenu.ShowAt(row);
    }

    private static StartupType StartupOf(object sender) => Enum.Parse<StartupType>((string)((FrameworkElement)sender).Tag);

    private async void RowDetails_Click(object sender, RoutedEventArgs e)
    {
        if (_menuRow is { } row) await ShowDetailsAsync(row);
    }

    private async void RowEdit_Click(object sender, RoutedEventArgs e)
    {
        if (_menuRow is { } row) await EditAsync(row);
    }

    private async void RowStart_Click(object sender, RoutedEventArgs e)
    {
        if (_menuRow is { } row) await ViewModel.StartCommand.ExecuteAsync(row);
    }

    private async void RowStop_Click(object sender, RoutedEventArgs e)
    {
        if (_menuRow is { } row) await ViewModel.StopCommand.ExecuteAsync(row);
    }

    private async void RowRestart_Click(object sender, RoutedEventArgs e)
    {
        if (_menuRow is { } row) await ViewModel.RestartCommand.ExecuteAsync(row);
    }

    private async void RowPause_Click(object sender, RoutedEventArgs e)
    {
        if (_menuRow is { } row) await ViewModel.PauseCommand.ExecuteAsync(row);
    }

    private async void RowResume_Click(object sender, RoutedEventArgs e)
    {
        if (_menuRow is { } row) await ViewModel.ResumeCommand.ExecuteAsync(row);
    }

    private async void RowStartup_Click(object sender, RoutedEventArgs e)
    {
        if (_menuRow is { } row) await ViewModel.SetStartupAsync(row, StartupOf(sender));
    }

    private void RowPin_Click(object sender, RoutedEventArgs e)
    {
        if (_menuRow is { } row) ViewModel.TogglePinCommand.Execute(row);
    }

    private async void RowCopy_Click(object sender, RoutedEventArgs e)
    {
        if (_menuRow is { } row) await ViewModel.CopyNameCommand.ExecuteAsync(row);
    }

    // A click comes from the user, who sees the row it is made on; so the row the button shows right then is the one that is meant.
    private async void RowStartButton_Click(object sender, RoutedEventArgs e) => await ViewModel.StartCommand.ExecuteAsync(RowOf(sender));

    private async void RowStopButton_Click(object sender, RoutedEventArgs e) => await ViewModel.StopCommand.ExecuteAsync(RowOf(sender));

    private async void RowRestartButton_Click(object sender, RoutedEventArgs e) => await ViewModel.RestartCommand.ExecuteAsync(RowOf(sender));

    private async void BatchStartup_Click(object sender, RoutedEventArgs e) => await ViewModel.SetStartupAsync(null, StartupOf(sender));

    private async void Shortcuts_Click(object sender, RoutedEventArgs e) => await ShowDialogAsync(() => _dialogs.ShowAsync(new ShortcutsDialog()));

    private async void ServiceList_ItemClick(object sender, ItemClickEventArgs e)
    {
        // A click that extends or toggles the selection is not a request to open the service.
        if (ViewModel.HasSeveralSelected || IsDown(Windows.System.VirtualKey.Control) || IsDown(Windows.System.VirtualKey.Shift)) return;
        await ShowDetailsAsync((ServiceRow)e.ClickedItem);
    }

    private void ServiceList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.Select([.. ServiceList.SelectedItems.Cast<ServiceRow>()]);

    private void ClearSelection_Click(object sender, RoutedEventArgs e) => ServiceList.SelectedItems.Clear();

    private void RowCheckBox_Click(object sender, RoutedEventArgs e)
    {
        var box = (CheckBox)sender;
        ServiceRow row = RowOf(box);
        if (box.IsChecked == true) ServiceList.SelectedItems.Add(row);
        else ServiceList.SelectedItems.Remove(row);
    }

    private async void StartAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await ViewModel.StartCommand.ExecuteAsync(null);
    }

    private async void StopAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await ViewModel.StopCommand.ExecuteAsync(null);
    }

    private async void RestartAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await ViewModel.RestartCommand.ExecuteAsync(null);
    }

    private async void EditAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        if (ViewModel.SelectedService is { } row) await EditAsync(row);
    }

    private void PinAccelerator_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        ViewModel.TogglePinCommand.Execute(null);
    }

    private static bool IsDown(Windows.System.VirtualKey key) =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
}
