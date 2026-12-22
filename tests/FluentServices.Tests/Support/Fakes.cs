using System.Collections.Concurrent;
using FluentServices.Notifications;
using FluentServices.ViewModels;

namespace FluentServices.Tests.Support;

/// <summary>Runs posted work at once, on the calling thread.</summary>
public sealed class InlineUiThread : IUiThread
{
    public void Post(Action action) => action();
}

/// <summary>Records every notification as one line of text, e.g. "Stopped Print Spooler".</summary>
public sealed class RecordingNotifier : INotifier
{
    public List<string> Shown { get; } = [];

    public void PinnedServiceStopped(string service) => Shown.Add($"Stopped {service}");
    public void PinnedServiceRunsAgain(string service) => Shown.Add($"RunsAgain {service}");
    public void HiddenToTray() => Shown.Add("HiddenToTray");
}

/// <summary>Answers prompts from a script and records what was asked.</summary>
public sealed class ScriptedPrompts : IPrompts
{
    public List<string> Shown { get; } = [];

    /// <summary>What <see cref="ConfirmAsync"/> answers.</summary>
    public bool Confirm { get; set; } = true;

    public Task ShowMessageAsync(string title, string message)
    {
        Shown.Add($"{title}: {message}");
        return Task.CompletedTask;
    }

    public Task ShowErrorAsync(string message)
    {
        Shown.Add($"Error: {message}");
        return Task.CompletedTask;
    }

    public Task<bool> ConfirmAsync(string title, string message, string confirmText, bool isDestructive = false, string? declineText = null)
    {
        Shown.Add(declineText is null ? $"{title}: {message} [{confirmText}]" : $"{title}: {message} [{confirmText}] [{declineText}]");
        return Task.FromResult(Confirm);
    }

    /// <summary>What <see cref="AskForTextAsync"/> answers; null stands for cancelling.</summary>
    public string? Text { get; set; }

    public Task<string?> AskForTextAsync(string title, string label, string initialText, string confirmText)
    {
        Shown.Add($"{title}: {label} [{initialText}]");
        return Task.FromResult(Text);
    }
}

/// <summary>Hands out the file it was told to; null means the user cancels.</summary>
public sealed class ScriptedFilePicker : IFilePicker
{
    public string? Choice { get; set; }

    /// <summary>What each picker was opened for, e.g. "open xml" or "save csv History".</summary>
    public List<string> Asked { get; } = [];

    public Task<string?> PickOpenFileAsync(string title, string typeName, string extension)
    {
        Asked.Add($"open {extension}");
        return Task.FromResult(Choice);
    }

    public Task<string?> PickSaveFileAsync(string title, string typeName, string extension, string suggestedFileName)
    {
        Asked.Add($"save {extension} {suggestedFileName}");
        return Task.FromResult(Choice);
    }
}

public sealed class FakeAppLifetime : IAppLifetime
{
    public bool IsElevated { get; set; }
    public bool ExitRequested { get; private set; }
    public bool RestartElevatedRequested { get; private set; }

    /// <summary>What <see cref="RestartElevated"/> answers: false stands for a declined consent prompt.</summary>
    public bool UserConsents { get; set; } = true;

    public void Exit() => ExitRequested = true;

    public bool DataDeletionRequested { get; private set; }

    public void ExitAndDeleteData()
    {
        DataDeletionRequested = true;
        ExitRequested = true;
    }

    public bool RestartElevated()
    {
        RestartElevatedRequested = true;
        return UserConsents;
    }
}

public sealed class FakeClipboard : IClipboard
{
    public string? Text { get; private set; }

    /// <summary>True while another program keeps the clipboard to itself: nothing can be copied.</summary>
    public bool IsBusy { get; set; }

    public bool SetText(string text)
    {
        if (IsBusy) return false;
        Text = text;
        return true;
    }
}

/// <summary>Records which services a view model led the window to.</summary>
public sealed class RecordingNavigator : IShellNavigator
{
    public List<string> Shown { get; } = [];

    public void ShowService(string name) => Shown.Add(name);
}

/// <summary>
/// A UI thread that is busy until the test lets it run what was posted to it. Any thread may
/// post, as to the real one.
/// </summary>
public sealed class BusyUiThread : IUiThread
{
    private readonly ConcurrentQueue<Action> _posted = new();

    public int PostedCount => _posted.Count;

    public void Post(Action action) => _posted.Enqueue(action);

    public void RunPosted()
    {
        while (_posted.TryDequeue(out Action? action)) action();
    }
}
