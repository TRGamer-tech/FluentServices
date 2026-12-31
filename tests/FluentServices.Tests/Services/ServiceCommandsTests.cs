using FluentServices.Services;
using FluentServices.Tests.Support;

namespace FluentServices.Tests.Services;

/// <summary>When the app asks for administrator rights, and when it does not.</summary>
public sealed class ServiceCommandsTests : IDisposable
{
    private readonly FakeServiceStore _store = new();
    private readonly FakeElevation _elevation = new();
    private readonly FakeAppLifetime _app = new();
    private readonly ServiceCatalog _catalog;
    private readonly ServiceCommands _commands;

    public ServiceCommandsTests()
    {
        _catalog = new ServiceCatalog(_store, new FakeServicePrograms(), TimeProvider.System);
        _commands = new ServiceCommands(new ServiceCommandRunner(_store, wait: _ => { }), _elevation, _app, _catalog);
    }

    public void Dispose() => _catalog.Dispose();

    [Fact]
    public async Task WhatThisUserMayDo_IsDoneWithoutAsking()
    {
        _store.Add("Mine", ServiceState.Stopped);

        CommandOutcome outcome = await _commands.ExecuteAsync(new ServiceCommand(ServiceVerb.Start, ["Mine"]));

        Assert.Empty(outcome.Failures);
        Assert.False(outcome.WasDeclined);
        Assert.Empty(_elevation.Asked);
        Assert.Equal(ServiceState.Running, _store.StateOf("Mine"));
    }

    [Fact]
    public async Task OnlyWhatWindowsRefuses_IsDoneAsAdministrator_InOneGo()
    {
        _store.Add("Mine").Add("Theirs").Add("AlsoTheirs").Protect("Theirs").Protect("AlsoTheirs");
        _elevation.Run = command =>
        {
            foreach (string name in command.Services) _store.Set(name, ServiceState.Stopped);
        };

        CommandOutcome outcome = await _commands.ExecuteAsync(new ServiceCommand(ServiceVerb.Stop, ["Mine", "Theirs", "AlsoTheirs"]));

        Assert.Empty(outcome.Failures);
        Assert.Equal(new ServiceCommand(ServiceVerb.Stop, ["Theirs", "AlsoTheirs"]), Assert.Single(_elevation.Asked));
        Assert.All(_catalog.Services.Values, service => Assert.Equal(ServiceState.Stopped, service.State));
    }

    [Fact]
    public async Task ANoOfTheUser_IsNoFailure_AndChangesNothing()
    {
        _store.Add("Theirs").Protect("Theirs");
        _elevation.Consents = false;

        CommandOutcome outcome = await _commands.ExecuteAsync(new ServiceCommand(ServiceVerb.Stop, ["Theirs"]));

        Assert.True(outcome.WasDeclined);
        Assert.Empty(outcome.Failures);
        Assert.Equal(ServiceState.Running, _store.StateOf("Theirs"));
    }

    [Fact]
    public async Task AnAppThatRunsAsAdministrator_DoesNotAskWindowsAgain()
    {
        _store.Add("Guarded").Protect("Guarded");
        _app.IsElevated = true;

        CommandOutcome outcome = await _commands.ExecuteAsync(new ServiceCommand(ServiceVerb.Stop, ["Guarded"]));

        Assert.Equal([new ServiceFailure("Guarded", ServiceErrors.AccessDenied)], outcome.Failures);
        Assert.Empty(_elevation.Asked);
    }

    [Fact]
    public async Task FailuresOfBothTries_AreReportedTogether()
    {
        _store.Add("Off", ServiceState.Stopped, StartupType.Disabled).Add("Theirs", ServiceState.Stopped).Protect("Theirs");
        _elevation.Failures = [new ServiceFailure("Theirs", ServiceErrors.LogonFailed)];

        CommandOutcome outcome = await _commands.ExecuteAsync(new ServiceCommand(ServiceVerb.Start, ["Off", "Theirs"]));

        Assert.Equal([new("Off", ServiceErrors.Disabled), new("Theirs", ServiceErrors.LogonFailed)], outcome.Failures);
    }

    /// <summary>The user closes the app while a service is on its way down: the restart goes on, or the service would stay stopped.</summary>
    [Fact]
    public async Task ARestart_KeepsTheProcessFromEndingHalfWay()
    {
        _store.Add("Spooler");
        bool? endsWithTheApp = null;
        _store.OnStop("Spooler", before =>
        {
            endsWithTheApp = Thread.CurrentThread.IsBackground;
            return before with { State = ServiceState.Stopped };
        });

        await _commands.ExecuteAsync(new ServiceCommand(ServiceVerb.Restart, ["Spooler"]));

        Assert.False(endsWithTheApp);
    }

    [Fact]
    public async Task TheCatalogKnowsTheOutcome_BeforeTheCommandCountsAsOver()
    {
        _store.Add("Spooler");
        await _catalog.ReloadAsync();
        var seen = new List<(ServiceState State, bool Busy)>();
        _catalog.Changed += (_, change) => seen.Add((change.Now["Spooler"].State, _commands.IsBusyWith("Spooler")));

        await _commands.ExecuteAsync(new ServiceCommand(ServiceVerb.Stop, ["Spooler"]));

        Assert.Equal([(ServiceState.Stopped, true)], seen);
        Assert.False(_commands.IsBusyWith("Spooler"));
    }

    /// <summary>What stops then does so on account of the user. Whatever else stops at the same time does not.</summary>
    [Theory]
    [InlineData(ServiceVerb.Stop, "Database", "Web", "Proxy")]
    [InlineData(ServiceVerb.Restart, "Database", "Web", "Proxy")]
    [InlineData(ServiceVerb.Configure)]
    public async Task ACommandUnderWay_IsAboutItsService_AndThoseThatNeedIt_UnlessItStopsNone(ServiceVerb verb, params string[] expected)
    {
        _store.Add("Network").Add("Database", dependsOn: ["Network"]).Add("Web", dependsOn: ["Database", "SomeDriver"]).Add("Proxy", dependsOn: ["web"]).Add("Other", dependsOn: ["Network"])
            .Protect("Database");
        await _catalog.ReloadAsync();
        string[] whileUnderWay = [];
        _elevation.Run = _ => whileUnderWay = BusyWith();

        await _commands.ExecuteAsync(new ServiceCommand(verb, ["database"]) { Startup = verb == ServiceVerb.Configure ? StartupType.Manual : null });

        Assert.Equal(expected, whileUnderWay);
        Assert.Empty(BusyWith());

        string[] BusyWith() => [.. _catalog.Services.Keys.Where(_commands.IsBusyWith)];
    }

    [Fact]
    public async Task AChangedSetUp_IsReadAgainRightAway()
    {
        _store.Add("Spooler");
        await _catalog.ReloadAsync();

        await _commands.ExecuteAsync(new ServiceCommand(ServiceVerb.Configure, ["Spooler"]) { Startup = StartupType.Disabled });

        Assert.Equal(StartupType.Disabled, _catalog.Services["Spooler"].Startup);
    }
}
