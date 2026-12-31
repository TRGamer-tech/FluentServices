using FluentServices.Services;
using FluentServices.Tests.Support;
using FluentServices.ViewModels;

namespace FluentServices.Tests.ViewModels;

public class ServiceEditorViewModelTests
{
    private readonly ScriptedCommands _commands = new();

    private ServiceEditorViewModel Edit(RecoverySettings? recovery = null, StartupType startup = StartupType.Automatic, bool isPerUser = false) => new(
        new ServiceRow(new ServiceInfo(
            new ServiceStatus("Spooler", "Print Spooler", ServiceState.Running) { IsPerUser = isPerUser },
            new ServiceConfiguration { Startup = startup },
            ServiceProgram.Unknown)),
        startup, recovery ?? new RecoverySettings(), _commands, new FakeAppLifetime());

    private static RecoverySettings Restarting(double minutes) => new()
    {
        Steps = [new(RecoveryAction.RestartService, TimeSpan.FromMinutes(minutes)), new(RecoveryAction.RestartService, TimeSpan.FromMinutes(minutes)), new(RecoveryAction.Nothing, TimeSpan.Zero)],
        ForgetAfter = TimeSpan.FromDays(2)
    };

    [Fact]
    public void TheForm_ShowsHowTheServiceIsSetUp()
    {
        ServiceEditorViewModel editor = Edit(Restarting(5), StartupType.AutomaticDelayed);

        Assert.Equal("Startup.AutomaticDelayed", editor.StartupNames[editor.StartupIndex]);
        Assert.Equal(["Recovery.Action.RestartService", "Recovery.Action.RestartService", "Recovery.Action.Nothing"],
            new[] { editor.FirstIndex, editor.SecondIndex, editor.LaterIndex }.Select(index => editor.ActionNames[index]));
        Assert.Equal((5, 2), (editor.RestartDelay, editor.ForgetAfterDays));
        Assert.True(editor.RestartsService);
        Assert.False(editor.RunsProgram);
    }

    [Fact]
    public async Task WithoutAChange_NothingIsWritten()
    {
        // Less than three steps, seconds that are no whole minutes, and a period that is no whole day: all of it stays as it is.
        var odd = new RecoverySettings { Steps = [new(RecoveryAction.RestartService, TimeSpan.FromSeconds(5))], ForgetAfter = TimeSpan.FromSeconds(900) };
        ServiceEditorViewModel editor = Edit(odd);

        Assert.True(await editor.SaveAsync());

        Assert.Empty(_commands.Commands);
    }

    /// <summary>A box for numbers rounds what it holds to ten digits when the focus leaves it.</summary>
    [Theory]
    [InlineData(5, 8 * 60 * 60)]
    [InlineData(100, 1)]
    [InlineData(599_999, 1_727_999_999)]
    public async Task ABoxTheUserOnlyPassedThrough_ChangesNothing(int delaySeconds, int periodSeconds)
    {
        TimeSpan delay = TimeSpan.FromSeconds(delaySeconds), period = TimeSpan.FromSeconds(periodSeconds);
        ServiceEditorViewModel editor = Edit(new RecoverySettings
        {
            Steps = [new(RecoveryAction.RestartService, delay), new(RecoveryAction.RestartService, delay * 2)],
            ForgetAfter = period
        });

        editor.RestartDelay = Rounded(editor.RestartDelay);
        editor.ForgetAfterDays = Rounded(editor.ForgetAfterDays);
        Assert.True(await editor.SaveAsync());
        Assert.Empty(_commands.Commands);

        editor.AlsoAfterErrors = true;
        Assert.True(await editor.SaveAsync());
        RecoverySettings written = Assert.Single(_commands.Commands).Recovery!;
        Assert.Equal((delay, period), (written.StepAfter(1).Delay, written.ForgetAfter));

        static double Rounded(double value) =>
            double.Parse(value.ToString("G10", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task OnlyTheHalfThatChanged_IsWritten()
    {
        ServiceEditorViewModel startup = Edit(Restarting(1));
        startup.StartupIndex = 2;
        Assert.True(await startup.SaveAsync());

        ServiceEditorViewModel recovery = Edit(Restarting(1));
        recovery.RestartDelay = 3;
        Assert.True(await recovery.SaveAsync());

        Assert.Equal((StartupType.Manual, null), (_commands.Commands[0].Startup, _commands.Commands[0].Recovery));
        Assert.Null(_commands.Commands[1].Startup);
        Assert.Equal(TimeSpan.FromMinutes(3), _commands.Commands[1].Recovery!.StepAfter(2).Delay);
        Assert.Equal(TimeSpan.FromDays(2), _commands.Commands[1].Recovery!.ForgetAfter);
    }

    [Fact]
    public async Task ANewAction_IsWritten_WithTheUsualDelay()
    {
        ServiceEditorViewModel editor = Edit();
        editor.FirstIndex = editor.ActionNames.ToList().IndexOf("Recovery.Action.RestartService");
        editor.SecondIndex = editor.ActionNames.ToList().IndexOf("Recovery.Action.RestartComputer");
        editor.ForgetAfterDays = 1;
        editor.AlsoAfterErrors = true;

        Assert.True(await editor.SaveAsync());

        Assert.Equal(
            new RecoverySettings
            {
                Steps = [new(RecoveryAction.RestartService, TimeSpan.FromMinutes(1)), new(RecoveryAction.RestartComputer, TimeSpan.FromMinutes(1)), new(RecoveryAction.Nothing, TimeSpan.Zero)],
                ForgetAfter = TimeSpan.FromDays(1),
                AlsoAfterErrors = true
            },
            Assert.Single(_commands.Commands).Recovery);
    }

    [Fact]
    public async Task TakingAllActionsAway_LeavesNone()
    {
        ServiceEditorViewModel editor = Edit(Restarting(1));
        editor.FirstIndex = editor.SecondIndex = editor.LaterIndex = 0;

        Assert.True(await editor.SaveAsync());

        Assert.Empty(Assert.Single(_commands.Commands).Recovery!.Steps);
    }

    [Fact]
    public async Task AnEmptyPeriod_StandsForNever()
    {
        ServiceEditorViewModel never = Edit(Restarting(1) with { ForgetAfter = null });
        Assert.True(double.IsNaN(never.ForgetAfterDays));
        Assert.True(await never.SaveAsync());
        Assert.Empty(_commands.Commands);

        ServiceEditorViewModel editor = Edit(Restarting(1));
        editor.ForgetAfterDays = double.NaN;
        Assert.True(await editor.SaveAsync());
        Assert.Null(Assert.Single(_commands.Commands).Recovery!.ForgetAfter);
    }

    [Fact]
    public async Task RunningAProgram_NeedsOne()
    {
        ServiceEditorViewModel editor = Edit();
        editor.LaterIndex = editor.ActionNames.ToList().IndexOf("Recovery.Action.RunProgram");
        Assert.True(editor.RunsProgram);

        Assert.False(await editor.SaveAsync());
        Assert.Equal("Editor.Error.ProgramMissing", editor.Problem);

        editor.Program = @"  C:\Tools\alarm.exe ";
        Assert.True(await editor.SaveAsync());
        Assert.Null(editor.Problem);
        Assert.Equal(@"C:\Tools\alarm.exe", Assert.Single(_commands.Commands).Recovery!.Program);
    }

    [Fact]
    public async Task AnActionWindowsConsoleDoesNotKnow_IsOfferedToAServiceThatHasIt_AndSurvives()
    {
        Assert.Equal(4, Edit().ActionNames.Count);
        ServiceEditorViewModel editor = Edit(new RecoverySettings { Steps = [new(RecoveryAction.RestartInOwnProcess, TimeSpan.FromSeconds(7))] });
        Assert.Equal(5, editor.ActionNames.Count);

        editor.AlsoAfterErrors = true;
        Assert.True(await editor.SaveAsync());

        Assert.Equal(new RecoveryStep(RecoveryAction.RestartInOwnProcess, TimeSpan.FromSeconds(7)), Assert.Single(_commands.Commands).Recovery!.StepAfter(1));
    }

    [Fact]
    public async Task AListThatLosesItsSelection_ChangesNothing()
    {
        ServiceEditorViewModel editor = Edit(Restarting(1));

        editor.FirstIndex = editor.StartupIndex = -1;

        Assert.True(await editor.SaveAsync());
        Assert.Empty(_commands.Commands);
    }

    [Fact]
    public async Task WhenItCannotBeSaved_TheFormStaysOpen_AndSaysWhy_UnlessTheUserKnows()
    {
        ServiceEditorViewModel editor = Edit();
        editor.StartupIndex = 3;

        _commands.Outcome = new CommandOutcome([new ServiceFailure("Spooler", ServiceErrors.AccessDenied)]);
        Assert.False(await editor.SaveAsync());
        Assert.Equal("Services.Error.Protected", editor.Problem);

        _commands.Outcome = new CommandOutcome([], WasDeclined: true);
        Assert.False(await editor.SaveAsync());
        Assert.False(editor.HasProblem);
    }
}
