using FluentServices.Services;
using FluentServices.TestService;

namespace FluentServices.Tests.Integration;

/// <summary>
/// The real Service Control Manager, with services the tests make for themselves. What the code
/// under test reads was set up with sc.exe, and what it changes is checked with sc.exe.
/// </summary>
public sealed class WindowsServiceStoreTests : IDisposable
{
    private readonly WindowsServices _windows = new();
    private readonly WindowsServiceStore _store = new();
    private readonly ServiceCommandRunner _runner;

    public WindowsServiceStoreTests() => _runner = new ServiceCommandRunner(_store);

    public void Dispose() => _windows.Dispose();

    /// <summary>Without administrator rights too, which is how the app usually runs.</summary>
    [SkippableFact]
    public void EveryServiceOfThisComputer_CanBeRead()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Only Windows has services.");

        IReadOnlyList<ServiceStatus> services = _store.GetStatuses();

        Assert.True(services.Count > 50, $"Windows has more services than {services.Count}.");
        Assert.Equal(services.Count, services.Select(service => service.Name.ToUpperInvariant()).Distinct().Count());
        Assert.All(services, service =>
        {
            Assert.NotEmpty(service.Name);
            Assert.NotEmpty(service.DisplayName);
            Assert.NotEqual(ServiceState.Unknown, service.State);
        });
        // Windows would not be up without this one, and starts it by itself.
        ServiceStatus log = services.Single(service => service.Name.Equals("EventLog", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(ServiceState.Running, log.State);
        Assert.True(log.ProcessId > 0);

        // Other tests make services and take them away again at the same time.
        int readable = 0, gone = 0;
        foreach (ServiceStatus service in services)
        {
            try
            {
                if (_store.GetConfiguration(service.Name).IsReadable) readable++;
            }
            catch (ServiceException ex) when (ex.Code == ServiceErrors.NotFound)
            {
                gone++;
            }
        }
        Assert.True(readable > (services.Count - gone) * 9 / 10, $"Only {readable} of {services.Count} services can be read, and {gone} went away meanwhile.");
        ServiceConfiguration setup = _store.GetConfiguration("EventLog");
        Assert.Equal(StartupType.Automatic, setup.Startup);
        Assert.Contains("svchost.exe", setup.CommandLine, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(setup.Description);
    }

    [SkippableFact]
    public void AServiceMadeElsewhere_IsReadTheWayItWasSetUp()
    {
        SkipWithoutRights();
        string needed = _windows.Create("Is needed");
        string name = _windows.Create(new ServiceSetup("Made elsewhere")
        {
            Description = "Set up with sc.exe: \"quotes\" & umlauts.",
            Start = "delayed-auto",
            Account = @"NT AUTHORITY\LocalService",
            Told = [Does.Pause],
            DependsOn = [needed]
        });

        ServiceStatus status = _store.GetStatus(name);
        ServiceConfiguration setup = _store.GetConfiguration(name);

        // Whether Windows has only just started itself is up to the machine.
        Assert.Equal(new ServiceStatus(name, "Made elsewhere", ServiceState.Stopped) { ExitCode = ServiceErrors.NeverStarted }, status with { IsYetToStart = false });
        Assert.Equal(new ServiceConfiguration
        {
            Startup = StartupType.AutomaticDelayed,
            Description = "Set up with sc.exe: \"quotes\" & umlauts.",
            Account = @"NT AUTHORITY\LocalService",
            CommandLine = $"\"{WindowsServices.ProgramFile}\" {Does.Pause}",
            DependsOn = [needed]
        }, setup);
        Assert.Equal([name], _store.GetDependents(needed, runningOnly: false).Select(dependent => dependent.Name));
        Assert.Empty(_store.GetDependents(needed, runningOnly: true));
        Assert.Contains(_store.GetStatuses(), service => service with { IsYetToStart = false } == status with { IsYetToStart = false });
    }

    [SkippableFact]
    public void AService_StartsPausesResumesAndStops()
    {
        SkipWithoutRights();
        string name = _windows.Create(new ServiceSetup("Does as told") { Told = [Does.Pause] });

        Succeed(ServiceVerb.Start, name);
        Assert.Equal("RUNNING", WindowsServices.StateOf(name));
        ServiceStatus running = _store.GetStatus(name);
        Assert.True(running is { State: ServiceState.Running, ProcessId: > 0, AcceptsStop: true, AcceptsPause: true }, running.ToString());

        Succeed(ServiceVerb.Pause, name);
        Assert.Equal("PAUSED", WindowsServices.StateOf(name));
        Succeed(ServiceVerb.Resume, name);
        Assert.Equal("RUNNING", WindowsServices.StateOf(name));

        Succeed(ServiceVerb.Restart, name);
        Assert.Equal("RUNNING", WindowsServices.StateOf(name));
        Assert.NotEqual(running.ProcessId, _store.GetStatus(name).ProcessId);

        Succeed(ServiceVerb.Stop, name);
        Assert.Equal("STOPPED", WindowsServices.StateOf(name));
        Assert.Equal(0, _store.GetStatus(name).ExitCode);
    }

    /// <summary>Three in a row: the last needs the second, and the second the first.</summary>
    [SkippableFact]
    public void Restarting_TakesTheRunningServicesThatDependOnItAlong_AndNoOthers()
    {
        SkipWithoutRights();
        string first = _windows.Create("First");
        string second = _windows.Create(new ServiceSetup("Second") { DependsOn = [first] });
        string third = _windows.Create(new ServiceSetup("Third") { DependsOn = [second] });
        string stopped = _windows.Create(new ServiceSetup("Not running") { DependsOn = [first] });
        Succeed(ServiceVerb.Start, third); // Windows starts what it needs.
        int[] before = [.. new[] { first, second, third }.Select(name => _store.GetStatus(name).ProcessId)];
        Assert.DoesNotContain(0, before);

        Succeed(ServiceVerb.Restart, first);

        Assert.All([first, second, third], name => Assert.Equal("RUNNING", WindowsServices.StateOf(name)));
        Assert.Equal("STOPPED", WindowsServices.StateOf(stopped));
        Assert.All(before.Zip([first, second, third]), was => Assert.NotEqual(was.First, _store.GetStatus(was.Second).ProcessId));

        Succeed(ServiceVerb.Stop, first);
        Assert.All([first, second, third], name => Assert.Equal("STOPPED", WindowsServices.StateOf(name)));
    }

    [SkippableFact]
    public void AServiceThatTakesItsTimeToStart_IsWaitedFor()
    {
        SkipWithoutRights();
        string name = _windows.Create(new ServiceSetup("Starts slowly") { Told = [Does.StartSlowly(seconds: 4)] });

        Succeed(ServiceVerb.Start, name);

        Assert.Equal("RUNNING", WindowsServices.StateOf(name));
    }

    [SkippableFact]
    public void WhatWindowsSaysAgainstACommand_IsReportedWithItsNumber()
    {
        SkipWithoutRights();
        string disabled = _windows.Create(new ServiceSetup("Disabled") { Start = "disabled" });
        string failing = _windows.Create(new ServiceSetup("Does not start") { Told = [Does.FailToStart(error: 1223)] });
        string plain = _windows.Create("Cannot be paused");
        Succeed(ServiceVerb.Start, plain);

        Assert.Equal([new ServiceFailure(disabled, ServiceErrors.Disabled)], Run(ServiceVerb.Start, disabled));
        Assert.Equal([new ServiceFailure(failing, 1223)], Run(ServiceVerb.Start, failing));
        Assert.Equal([new ServiceFailure("FsTests_NoSuchService", ServiceErrors.NotFound)], Run(ServiceVerb.Start, "FsTests_NoSuchService"));
        Assert.Equal(1052, Assert.Single(Run(ServiceVerb.Pause, plain)).Code); // ERROR_INVALID_SERVICE_CONTROL
        Assert.Equal(1223, _store.GetStatus(failing).ExitCode);
    }

    [SkippableTheory]
    [InlineData(StartupType.Automatic, "AUTO_START")]
    [InlineData(StartupType.AutomaticDelayed, "AUTO_START  (DELAYED)")]
    [InlineData(StartupType.Manual, "DEMAND_START")]
    [InlineData(StartupType.Disabled, "DISABLED")]
    public void TheStartupType_CanBeSet(StartupType startup, string inWindowsWords)
    {
        SkipWithoutRights();
        // From one that is neither of the four at first, so that each has something to change.
        string name = _windows.Create(new ServiceSetup("Gets a startup type") { Start = startup == StartupType.Manual ? "delayed-auto" : "demand" });

        Assert.Empty(_runner.Run(new ServiceCommand(ServiceVerb.Configure, [name]) { Startup = startup }));

        Assert.Equal(startup, _store.GetConfiguration(name).Startup);
        string line = WindowsServices.SettingsOf(name).Split('\n').Single(line => line.Contains("START_TYPE"));
        Assert.EndsWith(inWindowsWords, line.TrimEnd());
    }

    [SkippableFact]
    public void AnAutomaticServiceThatIsDelayed_CanBeMadeOneThatIsNot()
    {
        SkipWithoutRights();
        string name = _windows.Create(new ServiceSetup("No longer delayed") { Start = "delayed-auto" });

        Assert.Empty(_runner.Run(new ServiceCommand(ServiceVerb.Configure, [name]) { Startup = StartupType.Automatic }));

        Assert.Equal(StartupType.Automatic, _store.GetConfiguration(name).Startup);
        Assert.DoesNotContain("DELAYED", WindowsServices.SettingsOf(name));
    }

    [SkippableFact]
    public void WhatWindowsDoesAfterAFailure_CanBeSetAndReadAgain()
    {
        SkipWithoutRights();
        string name = _windows.Create("Is looked after");
        Assert.Equal(new RecoverySettings(), _store.GetRecovery(name));

        var recovery = new RecoverySettings
        {
            Steps =
            [
                new RecoveryStep(RecoveryAction.RestartService, TimeSpan.FromMinutes(1)),
                new RecoveryStep(RecoveryAction.RunProgram, TimeSpan.Zero),
                new RecoveryStep(RecoveryAction.RestartComputer, TimeSpan.FromMinutes(5))
            ],
            ForgetAfter = TimeSpan.FromDays(2),
            Program = "\"C:\\Program Files\\Tool\\tell.exe\" /service",
            AlsoAfterErrors = true
        };
        Assert.Empty(_runner.Run(new ServiceCommand(ServiceVerb.Configure, [name]) { Recovery = recovery }));

        Assert.Equal(recovery, _store.GetRecovery(name));
        string windows = WindowsServices.RecoveryOf(name);
        Assert.Contains("RESTART -- Delay = 60000 milliseconds", windows);
        Assert.Contains("REBOOT -- Delay = 300000 milliseconds", windows);
        Assert.Contains("172800", windows);
        Assert.Contains("tell.exe", windows);
        Assert.Contains("TRUE", windows);

        // And back to nothing at all, with a count that is never forgotten.
        var nothing = new RecoverySettings { ForgetAfter = null };
        Assert.Empty(_runner.Run(new ServiceCommand(ServiceVerb.Configure, [name]) { Recovery = nothing }));
        Assert.Empty(_store.GetRecovery(name).Steps);
        Assert.False(_store.GetRecovery(name).AlsoAfterErrors);
    }

    [SkippableFact]
    public void TheProgramOfAService_IsFoundWithItsMaker_AlsoBehindAHostOfWindows()
    {
        SkipWithoutRights();
        var programs = new WindowsServicePrograms();
        string name = _windows.Create("Has a program");

        ServiceProgram own = programs.Find(name, _store.GetConfiguration(name).CommandLine);
        ServiceProgram shared = programs.Find("EventLog", _store.GetConfiguration("EventLog").CommandLine);

        Assert.Equal(WindowsServices.ProgramFile, own.File, ignoreCase: true);
        Assert.Equal("TRGamer-tech", own.Company);
        Assert.False(own.IsFromMicrosoft);
        Assert.Equal("wevtsvc.dll", Path.GetFileName(shared.File), ignoreCase: true);
        Assert.True(shared.IsFromMicrosoft, shared.Company);
    }

    private void Succeed(ServiceVerb verb, string service) => Assert.Empty(Run(verb, service));

    private IReadOnlyList<ServiceFailure> Run(ServiceVerb verb, string service) => _runner.Run(new ServiceCommand(verb, [service]));

    private static void SkipWithoutRights() => Skip.IfNot(WindowsAccount.IsElevated, "Making a service needs administrator rights on Windows.");
}
