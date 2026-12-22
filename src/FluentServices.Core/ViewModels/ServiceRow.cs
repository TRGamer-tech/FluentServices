using CommunityToolkit.Mvvm.ComponentModel;
using FluentServices.Localization;
using FluentServices.Services;

namespace FluentServices.ViewModels;

/// <summary>One service as the list shows it. It stays the same object for as long as the service exists, whatever becomes of that.</summary>
public sealed partial class ServiceRow(ServiceInfo info) : ObservableObject
{
    /// <summary>What was last read about the service.</summary>
    public ServiceInfo Info { get; private set; } = info;

    /// <summary>The name that identifies the service, e.g. "Spooler".</summary>
    public string Name => Info.Name;

    /// <summary>The name people know it by, e.g. "Print Spooler".</summary>
    public string DisplayName => Info.DisplayName;

    public string Description => Info.Configuration.Description;

    /// <summary>The second line of the row: the name, and what the service is for if it says so.</summary>
    public string Subtitle => Description.Length > 0 ? $"{Name}  ·  {Description.ReplaceLineEndings(" ")}" : Name;

    public ServiceState State => Info.State;
    public string StateText => ServiceText.State(State);
    public string StartupText => ServiceText.Startup(Info.Startup);

    /// <summary>The startup type with whether triggers start the service as well.</summary>
    public string StartupDetailText => ServiceText.Startup(Info.Configuration);

    /// <summary>The error a stopped service ended with; empty when there is none to tell of.</summary>
    public string LastErrorText => ServiceText.LastError(Info.Status);
    public string AccountText => ServiceText.Account(Info);
    public bool IsDisabled => Info.Startup == StartupType.Disabled;
    public bool IsPerUser => Info.Status.IsPerUser;
    public bool IsReadable => Info.Configuration.IsReadable;
    public bool ShouldBeRunning => Info.ShouldBeRunning;

    /// <summary>The process of a service that runs; empty for one that does not.</summary>
    public string ProcessText => Info.Status.ProcessId > 0 ? Loc.Format("Services.ProcessFormat", Info.Status.ProcessId) : "";

    /// <summary>True from when a command for the service is given until it is carried out.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart), nameof(CanStop), nameof(CanRestart), nameof(CanPause), nameof(CanResume), nameof(IsChanging))]
    private bool _isBusy;

    /// <summary>Something is being done with the service, here or by another program.</summary>
    public bool IsChanging => IsBusy || State.IsPending();

    public bool CanStart => !IsBusy && State == ServiceState.Stopped && !IsDisabled;
    public bool CanStop => !IsBusy && State is ServiceState.Running or ServiceState.Paused && Info.Status.AcceptsStop;
    public bool CanRestart => CanStop && !IsDisabled;
    public bool CanPause => !IsBusy && State == ServiceState.Running && Info.Status.AcceptsPause;
    public bool CanResume => !IsBusy && State == ServiceState.Paused;

    [ObservableProperty] private bool _isSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PinSwitch))]
    private bool _isPinned;

    /// <summary>
    /// For the pin in the row. It shows <see cref="IsPinned"/>; setting it changes nothing here but
    /// asks, through <see cref="PinChangeRequested"/>, for the service to be pinned or not.
    /// </summary>
    /// <remarks>
    /// A list reuses its rows for other services, and a button that reported "toggled" while that
    /// happens could be taken for the user's wish to pin whichever service it shows next. Bound both
    /// ways to this property, it can only ever speak for its own service.
    /// </remarks>
    public bool PinSwitch
    {
        get => IsPinned;
        set
        {
            if (value == IsPinned) return;
            PinChangeRequested?.Invoke(this, value);
            if (value != IsPinned) OnPropertyChanged();
        }
    }

    /// <summary>The user asked for the service to be pinned (true) or not to be any more.</summary>
    public event Action<ServiceRow, bool>? PinChangeRequested;

    /// <summary>Takes over what was read about the same service. Selection, pin and the busy marker are kept.</summary>
    public void Update(ServiceInfo info)
    {
        if (ReferenceEquals(info, Info)) return;
        Info = info;

        // No name: whatever is derived from the information may have changed.
        OnPropertyChanged(string.Empty);
    }

    /// <summary>What a list shows for an item it has no template for, and what a screen reader announces for the row.</summary>
    public override string ToString() => $"{DisplayName}, {StateText}";
}
