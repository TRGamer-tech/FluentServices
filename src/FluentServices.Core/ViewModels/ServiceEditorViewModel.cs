using CommunityToolkit.Mvvm.ComponentModel;
using FluentServices.Localization;
using FluentServices.Services;

namespace FluentServices.ViewModels;

/// <summary>
/// The form for how a service is set up: when Windows starts it, and what Windows does when it
/// fails. Saving writes only the half of it that was changed.
/// </summary>
public sealed partial class ServiceEditorViewModel : ObservableObject
{
    /// <summary>What Windows' own console waits before it restarts the computer or runs a program, unless told otherwise.</summary>
    private static readonly TimeSpan UsualDelay = TimeSpan.FromMinutes(1);

    private static readonly StartupType[] StartupTypes = [StartupType.Automatic, StartupType.AutomaticDelayed, StartupType.Manual, StartupType.Disabled];

    private readonly RecoveryAction[] _actions;
    private readonly IServiceCommands _commands;
    private readonly IAppLifetime _app;
    private readonly StartupType _startupBefore;
    private readonly RecoverySettings _before;

    // What the form says right after it was filled in. Only what differs from that was changed by the user.
    private readonly RecoverySettings _unchanged;

    /// <param name="startup">When Windows starts the service, read as recently as <paramref name="recovery"/>: the row learns only now and then what another program changed.</param>
    public ServiceEditorViewModel(ServiceRow service, StartupType startup, RecoverySettings recovery, IServiceCommands commands, IAppLifetime app)
    {
        Service = service;
        _startupBefore = startup;
        _before = recovery;
        _commands = commands;
        _app = app;

        // An action that Windows' own console does not offer is only there for a service that has it.
        _actions = [RecoveryAction.Nothing, RecoveryAction.RestartService, RecoveryAction.RunProgram, RecoveryAction.RestartComputer,
            .. recovery.Uses(RecoveryAction.RestartInOwnProcess) ? new[] { RecoveryAction.RestartInOwnProcess } : []];
        StartupNames = [.. StartupTypes.Select(ServiceText.Startup)];
        ActionNames = [.. _actions.Select(action => Loc.Get("Recovery.Action." + action))];

        _startupIndex = Array.IndexOf(StartupTypes, startup);
        _firstIndex = Array.IndexOf(_actions, recovery.ActionAfter(1));
        _secondIndex = Array.IndexOf(_actions, recovery.ActionAfter(2));
        _laterIndex = Array.IndexOf(_actions, recovery.ActionAfter(3));
        _restartDelay = (recovery.Steps.FirstOrDefault(step => step.Action == RecoveryAction.RestartService)?.Delay ?? UsualDelay).TotalMinutes;
        _forgetAfterDays = recovery.ForgetAfter?.TotalDays ?? double.NaN;
        _program = recovery.Program;
        _alsoAfterErrors = recovery.AlsoAfterErrors;
        _unchanged = Entered();
    }

    public ServiceRow Service { get; }

    public string Heading => Loc.Format("Editor.TitleFormat", Service.DisplayName);

    /// <summary>For the copy of a service that Windows makes for each user: what is changed here is gone after the next sign-in.</summary>
    public bool IsPerUser => Service.IsPerUser;

    public IReadOnlyList<string> StartupNames { get; }

    /// <summary>-1 when the startup type is not known, or while nothing is selected.</summary>
    [ObservableProperty] private int _startupIndex;

    public IReadOnlyList<string> ActionNames { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RestartsService), nameof(RunsProgram))]
    private int _firstIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RestartsService), nameof(RunsProgram))]
    private int _secondIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RestartsService), nameof(RunsProgram))]
    private int _laterIndex;

    /// <summary>How many minutes Windows waits before it restarts the service.</summary>
    [ObservableProperty] private double _restartDelay;

    /// <summary>After how many days without a failure Windows counts anew. Not a number, which is an empty box, stands for never.</summary>
    [ObservableProperty] private double _forgetAfterDays;

    [ObservableProperty] private string _program;

    [ObservableProperty] private bool _alsoAfterErrors;

    /// <summary>Whether the delay before a restart matters.</summary>
    public bool RestartsService => Chosen().Contains(RecoveryAction.RestartService);

    /// <summary>Whether the program matters.</summary>
    public bool RunsProgram => Chosen().Contains(RecoveryAction.RunProgram);

    /// <summary>What keeps the form from being saved, in the user's language.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string? _problem;

    public bool HasProblem => Problem is not null;

    /// <summary>Saves what was changed. Windows may ask for administrator rights.</summary>
    /// <returns>False when it was not saved; <see cref="Problem"/> says why unless the user knows.</returns>
    public async Task<bool> SaveAsync()
    {
        Problem = null;
        if (RunsProgram && string.IsNullOrWhiteSpace(Program))
        {
            Problem = Loc.Get("Editor.Error.ProgramMissing");
            return false;
        }

        StartupType? startup = StartupIndex >= 0 && StartupTypes[StartupIndex] != _startupBefore ? StartupTypes[StartupIndex] : null;
        RecoverySettings entered = Entered();
        RecoverySettings? recovery = entered == _unchanged ? null : entered;
        if (startup is null && recovery is null) return true;

        CommandOutcome outcome = await _commands.ExecuteAsync(new ServiceCommand(ServiceVerb.Configure, [Service.Name]) { Startup = startup, Recovery = recovery });
        if (outcome.WasDeclined) return false;
        if (outcome.Failures.Count == 0) return true;

        Problem = ServiceText.Failure(Service.DisplayName, ServiceVerb.Configure, outcome.Failures[0].Code, Service.Info.Status, isElevated: true);
        return false;
    }

    private RecoveryAction[] Chosen() => [ActionAt(FirstIndex, 1), ActionAt(SecondIndex, 2), ActionAt(LaterIndex, 3)];

    // A list reports -1 while nothing is selected in it; then what the service has stays.
    private RecoveryAction ActionAt(int index, int failure) => index >= 0 && index < _actions.Length ? _actions[index] : _before.ActionAfter(failure);

    /// <summary>The recovery settings the way the form has them now.</summary>
    private RecoverySettings Entered()
    {
        RecoveryAction[] chosen = Chosen();
        var steps = new RecoveryStep[chosen.Length];
        for (int i = 0; i < steps.Length; i++)
        {
            RecoveryStep before = _before.StepAfter(i + 1);
            TimeSpan delay = chosen[i] switch
            {
                // One box for all restarts, as in Windows' console.
                RecoveryAction.RestartService => Whole(TimeSpan.FromMinutes(double.IsNaN(RestartDelay) ? 0 : Math.Max(0, RestartDelay)), TimeSpan.FromMilliseconds(1)),
                RecoveryAction.Nothing => TimeSpan.Zero,
                _ => chosen[i] == before.Action ? before.Delay : UsualDelay
            };
            steps[i] = new RecoveryStep(chosen[i], delay);
        }

        return new RecoverySettings
        {
            // Without anything to do there is nothing to keep count for either.
            Steps = chosen.All(action => action == RecoveryAction.Nothing) ? [] : steps,
            ForgetAfter = double.IsNaN(ForgetAfterDays) ? null : Whole(TimeSpan.FromDays(Math.Max(0, ForgetAfterDays)), TimeSpan.FromSeconds(1)),
            Program = Program.Trim(),
            AlsoAfterErrors = AlsoAfterErrors
        };
    }

    // A box for numbers rounds to ten digits whenever the focus leaves it. Five seconds are 0.08333333333 minutes then,
    // which is a little less. Windows counts the delay in milliseconds and the period in seconds.
    private static TimeSpan Whole(TimeSpan time, TimeSpan unit) => Math.Round(time / unit) * unit;
}
