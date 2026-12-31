using FluentServices.Services;
using FluentServices.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace FluentServices.Tests.Services;

public class ServiceCommandRunnerTests
{
    private readonly FakeServiceStore _store = new();
    private readonly FakeTimeProvider _time = new();
    private readonly ServiceCommandRunner _runner;
    private TimeSpan _waited;

    public ServiceCommandRunnerTests() => _runner = new ServiceCommandRunner(_store, _time, wait =>
    {
        _waited += wait;
        _time.Advance(wait);
    });

    private IReadOnlyList<ServiceFailure> Run(ServiceVerb verb, params string[] services) => _runner.Run(new ServiceCommand(verb, services));

    private static ServiceStatus Starting(ServiceStatus before, int progress) => before with { State = ServiceState.Starting, Progress = progress };

    [Fact]
    public void AStart_IsOverOnceTheServiceRuns()
    {
        _store.Add("Slow", ServiceState.Stopped);
        _store.OnStart("Slow", s => Starting(s, 1), s => Starting(s, 2), s => s with { State = ServiceState.Running });

        Assert.Empty(Run(ServiceVerb.Start, "Slow"));

        Assert.Equal(ServiceState.Running, _store.StateOf("Slow"));
        Assert.Equal(3 * ServiceCommandRunner.FirstPause, _waited);
    }

    [Fact]
    public void AServiceThatTakesItsTime_IsLookedAtFiveTimesASecond()
    {
        _store.Add("Slow", ServiceState.Stopped);
        _store.OnStart("Slow", [.. Enumerable.Range(1, 104).Select(step => (Func<ServiceStatus, ServiceStatus>)(s => Starting(s, step))), s => s with { State = ServiceState.Running }]);

        Assert.Empty(Run(ServiceVerb.Start, "Slow"));

        // 20, 40, 80 and 160 milliseconds, and from then on 200.
        Assert.Equal(TimeSpan.FromMilliseconds(300) + 100 * ServiceCommandRunner.LongestPause, _waited);
    }

    [Fact]
    public void AServiceThatEndsWithAnErrorWhileItStarts_FailsWithThatError()
    {
        _store.Add("Broken", ServiceState.Stopped);
        _store.OnStart("Broken", s => Starting(s, 1), s => s with { State = ServiceState.Stopped, ExitCode = 2 });

        Assert.Equal([new ServiceFailure("Broken", 2)], Run(ServiceVerb.Start, "Broken"));
    }

    [Fact]
    public void AServiceThatStartsAndEndsAtOnceWithoutAnError_IsToldApartFromOneThatRuns()
    {
        _store.Add("Brief", ServiceState.Stopped);
        _store.OnStart("Brief", s => s with { State = ServiceState.Stopped });

        Assert.Equal([new ServiceFailure("Brief", ServiceErrors.NotRunning)], Run(ServiceVerb.Start, "Brief"));
    }

    [Fact]
    public void StartingWhatRunsAlready_AndStoppingWhatIsStopped_IsNoFailure()
    {
        _store.Add("Up").Add("Down", ServiceState.Stopped);

        Assert.Empty(Run(ServiceVerb.Start, "Up"));
        Assert.Empty(Run(ServiceVerb.Stop, "Down"));

        Assert.Empty(_store.Calls);
    }

    [Fact]
    public void APausedService_IsStartedByLettingItRunOn()
    {
        _store.Add("Paused", ServiceState.Paused, canPause: true);

        Assert.Empty(Run(ServiceVerb.Start, "Paused"));

        Assert.Equal(["Resume Paused"], _store.Calls);
        Assert.Equal(ServiceState.Running, _store.StateOf("Paused"));
    }

    [Fact]
    public void PausingAndResuming_WaitForTheServiceAsWell()
    {
        _store.Add("Player", canPause: true);

        Assert.Empty(Run(ServiceVerb.Pause, "Player"));
        Assert.Equal(ServiceState.Paused, _store.StateOf("Player"));

        Assert.Empty(Run(ServiceVerb.Resume, "Player"));
        Assert.Equal(ServiceState.Running, _store.StateOf("Player"));
    }

    [Fact]
    public void AServiceOthersNeed_IsStoppedAfterThem_InTheOrderWindowsWantsIt()
    {
        _store.Add("Base").Add("Middle", dependsOn: ["Base"]).Add("Top", dependsOn: ["Middle"]).Add("Idle", ServiceState.Stopped, dependsOn: ["Base"]);

        Assert.Empty(Run(ServiceVerb.Stop, "Base"));

        Assert.Equal(["Stop Top", "Stop Middle", "Stop Base"], _store.Calls);
    }

    [Fact]
    public void ARestart_BringsBackWhatHadToStopForIt_AndNothingElse()
    {
        _store.Add("Base").Add("Middle", dependsOn: ["Base"]).Add("Top", dependsOn: ["Middle"]).Add("Idle", ServiceState.Stopped, dependsOn: ["Base"]);

        Assert.Empty(Run(ServiceVerb.Restart, "Base"));

        Assert.Equal(["Stop Top", "Stop Middle", "Stop Base", "Start Base", "Start Middle", "Start Top"], _store.Calls);
        Assert.Equal(ServiceState.Stopped, _store.StateOf("Idle"));
    }

    [Fact]
    public void RestartingSeveralServicesThatNeedEachOther_RestartsEachOnce()
    {
        _store.Add("Base").Add("Top", dependsOn: ["Base"]);

        Assert.Empty(Run(ServiceVerb.Restart, "Base", "Top"));

        Assert.Equal(["Stop Top", "Stop Base", "Start Base", "Start Top"], _store.Calls);
    }

    [Fact]
    public void RestartingAStoppedService_StartsIt()
    {
        _store.Add("Down", ServiceState.Stopped);

        Assert.Empty(Run(ServiceVerb.Restart, "Down"));

        Assert.Equal(["Start Down"], _store.Calls);
    }

    [Theory]
    [InlineData(ServiceVerb.Stop)]
    [InlineData(ServiceVerb.Restart)]
    public void WhenOneOfThoseInTheWayMayNotBeStopped_NoneIs(ServiceVerb verb)
    {
        _store.Add("Base").Add("First", dependsOn: ["Base"]).Add("Guarded", dependsOn: ["Base"]).Protect("Guarded");

        Assert.Equal([new ServiceFailure("Base", ServiceErrors.AccessDenied)], Run(verb, "Base"));

        Assert.Empty(_store.Calls);
        Assert.Equal(ServiceState.Running, _store.StateOf("First"));
    }

    [Fact]
    public void ARestart_NeedsTheRightToStartAsWell_BeforeItStopsAnything()
    {
        _store.Add("Spooler").Protect("Spooler", ServiceAccess.Start);

        Assert.Equal([new ServiceFailure("Spooler", ServiceErrors.AccessDenied)], Run(ServiceVerb.Restart, "Spooler"));

        Assert.Equal(ServiceState.Running, _store.StateOf("Spooler"));
    }

    [Fact]
    public void WhenAServiceCannotBeStopped_WhatWasStoppedForItRunsAgain()
    {
        _store.Add("Base").Add("Top", dependsOn: ["Base"]);
        _store.Fail("Base", "Stop", ServiceErrors.Busy);

        Assert.Equal([new ServiceFailure("Base", ServiceErrors.Busy)], Run(ServiceVerb.Restart, "Base"));

        Assert.Equal(["Stop Top", "Start Top"], _store.Calls);
        Assert.Equal(ServiceState.Running, _store.StateOf("Top"));
    }

    [Fact]
    public void WhenOneThatHadToStopDoesNotComeBack_TheOthersDo_AndItIsReported()
    {
        _store.Add("Base").Add("A", dependsOn: ["Base"]).Add("B", dependsOn: ["Base"]);
        _store.Fail("B", "Start", ServiceErrors.LogonFailed);

        Assert.Equal([new ServiceFailure("Base", ServiceErrors.LogonFailed)], Run(ServiceVerb.Restart, "Base"));

        Assert.Equal(ServiceState.Running, _store.StateOf("Base"));
        Assert.Equal(ServiceState.Running, _store.StateOf("A"));
        Assert.Equal(ServiceState.Stopped, _store.StateOf("B"));
    }

    [Fact]
    public void AServiceThatIsStillOnItsWay_IsWaitedFor_BeforeItIsAskedForAnything()
    {
        _store.Add("Busy", ServiceState.Stopped);
        _store.OnStart("Busy", s => Starting(s, 1), s => Starting(s, 2), s => s with { State = ServiceState.Running, AcceptsStop = true });
        _store.Start("Busy");
        _store.Calls.Clear();

        Assert.Empty(Run(ServiceVerb.Stop, "Busy"));

        Assert.Equal(["Stop Busy"], _store.Calls);
        Assert.Equal(ServiceState.Stopped, _store.StateOf("Busy"));
    }

    [Fact]
    public void AServiceThatGetsStuck_IsGivenUpOn_AfterAMinute()
    {
        _store.Add("Stuck", ServiceState.Stopped);
        _store.OnStart("Stuck", s => Starting(s, 1));

        Assert.Equal([new ServiceFailure("Stuck", ServiceErrors.TimedOut)], Run(ServiceVerb.Start, "Stuck"));

        Assert.InRange(_waited, ServiceCommandRunner.Patience, ServiceCommandRunner.Patience + TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void AServiceThatGetsOnWithIt_GetsItsTimeAnewWithEveryStep()
    {
        _store.Add("Large", ServiceState.Stopped);
        // Five steps, each of which takes the better part of a minute.
        _store.OnStart("Large", [.. Enumerable.Range(0, 5 * 250).Select(look => (Func<ServiceStatus, ServiceStatus>)(s => Starting(s, 1 + look / 250))), s => s with { State = ServiceState.Running }]);

        Assert.Empty(Run(ServiceVerb.Start, "Large"));

        Assert.True(_waited > 4 * ServiceCommandRunner.Patience, $"It only took {_waited}.");
    }

    [Theory]
    [InlineData(120, 120)]
    [InlineData(24 * 60 * 60, 180)]
    public void AServiceThatAsksForMoreTime_GetsIt_WithinReason(int asksForSeconds, int getsSeconds)
    {
        _store.Add("Stuck", ServiceState.Stopped);
        _store.OnStart("Stuck", s => Starting(s, 1) with { NextStepWithin = TimeSpan.FromSeconds(asksForSeconds) });

        Assert.Single(Run(ServiceVerb.Start, "Stuck"));

        Assert.InRange(_waited.TotalSeconds, getsSeconds, getsSeconds + 1);
    }

    [Fact]
    public void AServiceThatFails_DoesNotKeepTheOthersFromHavingTheirTurn()
    {
        _store.Add("A", ServiceState.Stopped).Add("B", ServiceState.Stopped, StartupType.Disabled).Add("C", ServiceState.Stopped);

        IReadOnlyList<ServiceFailure> failures = Run(ServiceVerb.Start, "A", "B", "Gone", "C");

        Assert.Equal([new("B", ServiceErrors.Disabled), new("Gone", ServiceErrors.NotFound)], failures);
        Assert.Equal(["Start A", "Start C"], _store.Calls);
    }

    [Fact]
    public void Configuring_ChangesOnlyWhatTheCommandNames()
    {
        _store.Add("Spooler");
        var recovery = new RecoverySettings { Steps = [new(RecoveryAction.RestartService, TimeSpan.FromMinutes(1))] };

        _runner.Run(new ServiceCommand(ServiceVerb.Configure, ["Spooler"]) { Startup = StartupType.Manual });
        _runner.Run(new ServiceCommand(ServiceVerb.Configure, ["Spooler"]) { Recovery = recovery });

        Assert.Equal(["SetStartup Spooler Manual", "SetRecovery Spooler"], _store.Calls);
        Assert.Equal(recovery, _store.RecoveryOf("Spooler"));
    }

    [Fact]
    public void HavingAServiceRestarted_TakesTheRightToStartIt_BeforeAnythingIsChanged()
    {
        _store.Add("Spooler").Protect("Spooler", ServiceAccess.Start);
        var command = new ServiceCommand(ServiceVerb.Configure, ["Spooler"])
        {
            Startup = StartupType.Manual,
            Recovery = new RecoverySettings { Steps = [new(RecoveryAction.RestartService, TimeSpan.Zero)] }
        };

        Assert.Equal([new ServiceFailure("Spooler", ServiceErrors.AccessDenied)], _runner.Run(command));

        Assert.Empty(_store.Calls);
    }
}
