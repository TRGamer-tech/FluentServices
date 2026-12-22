using FluentServices.Shell;
using FluentServices.Updates;
using FluentServices.ViewModels;

namespace FluentServices.Dialogs;

/// <summary>Shows the welcome tour and release notes in one window, through that window's queue of dialogs.</summary>
public sealed class WelcomeDialogs(IDialogService dialogs) : IWelcomeDialogs
{
    public Task ShowTourAsync() => dialogs.ShowAsync(new WelcomeTourDialog(new WelcomeTourViewModel()));

    public Task ShowReleaseNotesAsync(ReleaseNotes notes) => dialogs.ShowAsync(new ReleaseNotesDialog(notes));
}
