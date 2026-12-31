using FluentServices.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentServices.Dialogs;

/// <summary>What the user asked for in the details of a service. The dialog closes; the list carries it out.</summary>
public enum ServiceDetailsRequest
{
    None,
    Start,
    Stop,
    Restart,
    Pause,
    Resume,
    Edit
}

/// <summary>One service at a glance: how it is set up, what it needs and what needs it, and what became of it.</summary>
public sealed partial class ServiceDetailsDialog : ContentDialog
{
    public ServiceDetailsDialog(ServiceDetailsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Opened += async (_, _) => await ViewModel.LoadAsync();

        // The dialog follows the service's row in the list, which stays when the dialog goes. The row would
        // keep all that was shown here in memory, the history above all.
        Closed += (_, _) => Bindings.StopTracking();
    }

    public ServiceDetailsViewModel ViewModel { get; }

    public ServiceDetailsRequest Request { get; private set; }

    public static Visibility VisibleIfText(string text) => text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility VisibleIfAny(IReadOnlyList<string> lines) => lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    private void Request_Click(object sender, RoutedEventArgs e)
    {
        Request = Enum.Parse<ServiceDetailsRequest>((string)((FrameworkElement)sender).Tag);
        Hide();
    }
}
