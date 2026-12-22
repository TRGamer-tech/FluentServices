using FluentServices.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace FluentServices.Dialogs;

/// <summary>The form for when Windows starts a service, and what Windows does when it fails.</summary>
public sealed partial class ServiceEditorDialog : ContentDialog
{
    public ServiceEditorDialog(ServiceEditorViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public ServiceEditorViewModel ViewModel { get; }

    private async void Save_Click(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // The dialog stays open until the change is really saved; what is in the way shows at the
        // top. It is kept open from the start, so that a failure nobody foresaw does not close it
        // and throw away what was entered.
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        args.Cancel = true;
        IsPrimaryButtonEnabled = false;
        try
        {
            args.Cancel = !await ViewModel.SaveAsync();
            if (args.Cancel) EditorScroller.ChangeView(null, 0, null);
        }
        finally
        {
            IsPrimaryButtonEnabled = true;
            deferral.Complete();
        }
    }
}
