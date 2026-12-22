using System.Runtime.InteropServices;
using static FluentServices.Services.ServiceControlManager;

namespace FluentServices.Services;

/// <summary>The services of this computer. The only code in the app that talks to the Service Control Manager.</summary>
public sealed class WindowsServiceStore : IServiceStore
{
    /// <summary>
    /// How long Windows may take from its own start until it has started all services that start with
    /// it. The delayed ones begin after two minutes and come one after the other.
    /// </summary>
    private static readonly TimeSpan StartOfWindows = TimeSpan.FromMinutes(5);

    // The largest answers Windows gives to the questions below, as its documentation has them.
    private const int MostForAllServices = 256 * 1024, MostForDependents = 64 * 1024, MostForOneService = 8 * 1024;

    public IReadOnlyList<ServiceStatus> GetStatuses()
    {
        using ServiceHandle manager = OpenManager(ManagerAccess.Connect | ManagerAccess.EnumerateServices);
        using var answer = new Buffer(MostForAllServices);
        var services = new List<ServiceStatus>();
        int next = 0;
        bool complete;
        do
        {
            complete = EnumServicesStatusEx(manager, ProcessInformation, Win32Services, AnyState, answer.At, answer.Size, out _, out int count, ref next, null);
            if (!complete && Marshal.GetLastWin32Error() is not MoreData and var error) throw new ServiceException("", error);

            int size = Marshal.SizeOf<ServiceEntry>();
            for (int i = 0; i < count; i++)
            {
                var entry = Marshal.PtrToStructure<ServiceEntry>(answer.At + i * size);
                services.Add(StatusOf(TextAt(entry.Name), TextAt(entry.DisplayName), entry.Status));
            }
        }
        while (!complete);
        return services;
    }

    public ServiceStatus GetStatus(string service)
    {
        using ServiceHandle manager = OpenManager(ManagerAccess.Connect);
        using ServiceHandle handle = Open(manager, service, ServiceRights.QueryStatus);
        return StatusOf(manager, handle, service);
    }

    public ServiceConfiguration GetConfiguration(string service)
    {
        using ServiceHandle manager = OpenManager(ManagerAccess.Connect);
        ServiceHandle handle;
        try
        {
            handle = Open(manager, service, ServiceRights.QueryConfiguration);
        }
        catch (ServiceException ex) when (ex.Code == ServiceErrors.AccessDenied)
        {
            return ServiceConfiguration.Unreadable;
        }

        using (handle)
        using (var answer = new Buffer(MostForOneService))
        {
            if (!QueryServiceConfig(handle, answer.At, answer.Size, out _)) throw Refusal(service);
            var set = Marshal.PtrToStructure<ServiceSetup>(answer.At);

            // Copied before the buffer takes the next answer.
            int startType = set.StartType;
            string commandLine = TextAt(set.CommandLine), account = TextAt(set.Account);
            ValueList<string> dependsOn = TextsAt(set.Dependencies).Where(name => name[0] != GroupPrefix).ToValueList();

            return new ServiceConfiguration
            {
                Startup = startType switch
                {
                    AutoStart when ReadExtra<int>(handle, ExtraDelayedStart, answer) is not (null or 0) => StartupType.AutomaticDelayed,
                    AutoStart => StartupType.Automatic,
                    DemandStart => StartupType.Manual,
                    DisabledStart => StartupType.Disabled,
                    _ => StartupType.Unknown
                },
                HasTriggers = ReadExtra<int>(handle, ExtraTriggers, answer) is not (null or 0),
                Description = ReadExtra<nint>(handle, ExtraDescription, answer) is { } text ? TextAt(text) : "",
                Account = account,
                CommandLine = commandLine,
                DependsOn = dependsOn
            };
        }
    }

    public RecoverySettings GetRecovery(string service)
    {
        using ServiceHandle manager = OpenManager(ManagerAccess.Connect);
        using ServiceHandle handle = Open(manager, service, ServiceRights.QueryConfiguration);
        using var answer = new Buffer(MostForOneService);

        bool alsoAfterErrors = ReadExtra<int>(handle, ExtraFailureFlag, answer) is not (null or 0);
        if (ReadExtra<FailureActions>(handle, ExtraFailureActions, answer) is not { } actions) throw Refusal(service);

        var steps = new RecoveryStep[actions.Count];
        for (int i = 0; i < steps.Length; i++)
        {
            var step = Marshal.PtrToStructure<FailureAction>(actions.Actions + i * Marshal.SizeOf<FailureAction>());
            var action = (RecoveryAction)step.Type;
            steps[i] = new RecoveryStep(Enum.IsDefined(action) ? action : RecoveryAction.Nothing, TimeSpan.FromMilliseconds(step.Delay));
        }
        return new RecoverySettings
        {
            Steps = steps,
            ForgetAfter = actions.ResetPeriod == Never ? null : TimeSpan.FromSeconds(actions.ResetPeriod),
            Program = TextAt(actions.Command),
            AlsoAfterErrors = alsoAfterErrors
        };
    }

    public IReadOnlyList<ServiceStatus> GetDependents(string service, bool runningOnly)
    {
        using ServiceHandle manager = OpenManager(ManagerAccess.Connect);
        using ServiceHandle handle = Open(manager, service, ServiceRights.EnumerateDependents);
        using var answer = new Buffer(MostForDependents);
        if (!EnumDependentServices(handle, runningOnly ? ActiveState : AnyState, answer.At, answer.Size, out _, out int count)) throw Refusal(service);

        var dependents = new List<ServiceStatus>(count);
        int size = Marshal.SizeOf<DependentEntry>();
        for (int i = 0; i < count; i++)
        {
            var entry = Marshal.PtrToStructure<DependentEntry>(answer.At + i * size);
            dependents.Add(new ServiceStatus(TextAt(entry.Name), TextAt(entry.DisplayName), (ServiceState)entry.State));
        }
        return dependents;
    }

    public void RequireAccess(string service, ServiceAccess access)
    {
        ServiceRights rights = 0;
        if (access.HasFlag(ServiceAccess.Start)) rights |= ServiceRights.Start;
        if (access.HasFlag(ServiceAccess.Stop)) rights |= ServiceRights.Stop;
        if (access.HasFlag(ServiceAccess.PauseAndResume)) rights |= ServiceRights.PauseContinue;
        if (access.HasFlag(ServiceAccess.Configure)) rights |= ServiceRights.ChangeConfiguration;

        using ServiceHandle manager = OpenManager(ManagerAccess.Connect);
        Open(manager, service, rights).Dispose();
    }

    public void Start(string service)
    {
        using ServiceHandle manager = OpenManager(ManagerAccess.Connect);
        using ServiceHandle handle = Open(manager, service, ServiceRights.Start);
        if (!StartService(handle, 0, 0)) throw Refusal(service);
    }

    public void Stop(string service) => Send(service, ControlStop, ServiceRights.Stop);

    public void Pause(string service) => Send(service, ControlPause, ServiceRights.PauseContinue);

    public void Resume(string service) => Send(service, ControlContinue, ServiceRights.PauseContinue);

    public void SetStartup(string service, StartupType startup)
    {
        int startType = startup switch
        {
            StartupType.Automatic or StartupType.AutomaticDelayed => AutoStart,
            StartupType.Manual => DemandStart,
            StartupType.Disabled => DisabledStart,
            _ => throw new ArgumentOutOfRangeException(nameof(startup), startup, "A service cannot be given an unknown startup type.")
        };

        using ServiceHandle manager = OpenManager(ManagerAccess.Connect);
        using ServiceHandle handle = Open(manager, service, ServiceRights.ChangeConfiguration | ServiceRights.QueryConfiguration);
        if (!ChangeServiceConfig(handle, NoChange, startType, NoChange, null, null, 0, null, null, null, null)) throw Refusal(service);

        // Windows keeps the delay next to the startup type and takes it for automatic services only.
        // A service that is made one again later starts without the delay it once had.
        if (startType != AutoStart) return;
        int delayed = startup == StartupType.AutomaticDelayed ? 1 : 0;
        using var answer = new Buffer(sizeof(int));
        if ((ReadExtra<int>(handle, ExtraDelayedStart, answer) ?? 0) == delayed) return;
        if (!ChangeServiceConfig2(handle, ExtraDelayedStart, ref delayed)) throw Refusal(service);
    }

    public void SetRecovery(string service, RecoverySettings recovery)
    {
        // Windows checks these when the action is set, not only when it is carried out.
        ServiceRights rights = ServiceRights.ChangeConfiguration;
        if (recovery.RestartsService) rights |= ServiceRights.Start;
        if (recovery.Uses(RecoveryAction.RestartComputer)) Privileges.Enable(Privileges.Shutdown);

        using ServiceHandle manager = OpenManager(ManagerAccess.Connect);
        using ServiceHandle handle = Open(manager, service, rights);

        int size = Marshal.SizeOf<FailureAction>();
        // Never without room for one: a list that is missing means that nothing is to change, an empty one that it goes.
        using var steps = new Buffer(Math.Max(1, recovery.Steps.Count) * size);
        for (int i = 0; i < recovery.Steps.Count; i++)
        {
            RecoveryStep step = recovery.Steps[i];
            Marshal.StructureToPtr(new FailureAction { Type = (int)step.Action, Delay = (uint)step.Delay.TotalMilliseconds }, steps.At + i * size, fDeleteOld: false);
        }

        nint command = Marshal.StringToHGlobalUni(recovery.Program);
        try
        {
            var actions = new FailureActions
            {
                ResetPeriod = recovery.ForgetAfter is { } period ? (uint)period.TotalSeconds : Never,
                RebootMessage = 0, // stays as it is
                Command = command,
                Count = recovery.Steps.Count,
                Actions = steps.At
            };
            if (!ChangeServiceConfig2(handle, ExtraFailureActions, ref actions)) throw Refusal(service);
        }
        finally
        {
            Marshal.FreeHGlobal(command);
        }

        int alsoAfterErrors = recovery.AlsoAfterErrors ? 1 : 0;
        if (!ChangeServiceConfig2(handle, ExtraFailureFlag, ref alsoAfterErrors)) throw Refusal(service);
    }

    private static void Send(string service, int control, ServiceRights rights)
    {
        using ServiceHandle manager = OpenManager(ManagerAccess.Connect);
        using ServiceHandle handle = Open(manager, service, rights);
        if (!ControlService(handle, control, out _)) throw Refusal(service);
    }

    private static ServiceHandle OpenManager(ManagerAccess access)
    {
        ServiceHandle manager = OpenSCManager(null, null, access);
        return manager.IsInvalid ? throw Refusal("") : manager;
    }

    private static ServiceHandle Open(ServiceHandle manager, string service, ServiceRights rights)
    {
        ServiceHandle handle = OpenService(manager, service, rights);
        return handle.IsInvalid ? throw Refusal(service) : handle;
    }

    /// <summary>What Windows said about the call that has just failed.</summary>
    private static ServiceException Refusal(string service) => new(service, Marshal.GetLastWin32Error());

    private static ServiceStatus StatusOf(ServiceHandle manager, ServiceHandle handle, string service)
    {
        if (!QueryServiceStatusEx(handle, ProcessInformation, out ProcessStatus status, Marshal.SizeOf<ProcessStatus>(), out _)) throw Refusal(service);

        // Services have at most 256 characters in either name.
        var name = new char[257];
        int length = name.Length;
        string displayName = GetServiceDisplayName(manager, service, name, ref length) ? new string(name, 0, length) : service;
        return StatusOf(service, displayName, status);
    }

    private static ServiceStatus StatusOf(string name, string displayName, in ProcessStatus status) => new(name, displayName, (ServiceState)status.State)
    {
        ProcessId = status.ProcessId,
        AcceptsStop = (status.Accepts & AcceptStop) != 0,
        AcceptsPause = (status.Accepts & AcceptPauseContinue) != 0,
        ExitCode = status.ExitCode,
        OwnExitCode = status.ServiceExitCode,
        IsYetToStart = status.State == (int)ServiceState.Stopped && status.ExitCode == ServiceErrors.NeverStarted && Environment.TickCount64 < StartOfWindows.TotalMilliseconds,
        IsPerUser = (status.ServiceType & UserServiceInstance) != 0,
        Progress = status.CheckPoint,
        NextStepWithin = TimeSpan.FromMilliseconds((uint)status.WaitHint)
    };

    /// <summary>One of the settings that Windows hands out one by one. Null when it does not: not every Windows and not every service has all of them.</summary>
    private static T? ReadExtra<T>(ServiceHandle handle, int level, Buffer answer) where T : struct =>
        QueryServiceConfig2(handle, level, answer.At, answer.Size, out _) ? Marshal.PtrToStructure<T>(answer.At) : null;

    private static string TextAt(nint text) => text == 0 ? "" : Marshal.PtrToStringUni(text) ?? "";

    // Several texts one after the other, each with a zero at its end and the list with one more.
    private static IEnumerable<string> TextsAt(nint texts)
    {
        while (texts != 0 && Marshal.PtrToStringUni(texts) is { Length: > 0 } text)
        {
            yield return text;
            texts += (text.Length + 1) * sizeof(char);
        }
    }

    /// <summary>Memory for an answer of Windows.</summary>
    private sealed class Buffer(int size) : IDisposable
    {
        public nint At { get; private set; } = Marshal.AllocHGlobal(size);
        public int Size { get; } = size;

        public void Dispose()
        {
            Marshal.FreeHGlobal(At);
            At = 0;
        }
    }
}
