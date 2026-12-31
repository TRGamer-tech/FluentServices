using FluentServices.Services;
using FluentServices.Settings;
using FluentServices.Tests.Support;

namespace FluentServices.Tests.Services;

public sealed class PinnedServicesTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly FakeServiceStore _store = new();
    private readonly ScriptedCommands _commands = new();
    private readonly RecordingNotifier _notifier = new();
    private readonly SettingsStore _settings;
    private readonly ServiceCatalog _catalog;
    private readonly PinnedServices _pinned;
    private int _changes;

    public PinnedServicesTests()
    {
        _settings = new SettingsStore(_folder.Paths);
        _catalog = new ServiceCatalog(_store, new FakeServicePrograms(), TimeProvider.System);
        _pinned = new PinnedServices(_settings, _catalog, _commands, _notifier);
        _pinned.Changed += (_, _) => _changes++;
    }

    public void Dispose()
    {
        _pinned.Dispose();
        _catalog.Dispose();
        _settings.Dispose();
        _folder.Dispose();
    }

    private void Pin(params string[] names) => _settings.Update(settings => settings with { PinnedServices = names });

    private async Task LooksAsync(int times = 1)
    {
        for (int i = 0; i < times; i++) await _catalog.LookAsync();
    }

    [Fact]
    public async Task ThePinnedServices_AreInTheOrderOfTheirDisplayNames_AndOnlyThoseThereAre()
    {
        _store.Add("a", displayName: "Zebra").Add("b", displayName: "Apple").Add("c", displayName: "Mango");
        await LooksAsync();

        Pin("A", "B", "Gone");

        Assert.Equal(["Apple", "Zebra"], _pinned.Services.Select(service => service.DisplayName));
        Assert.Equal(1, _changes);
    }

    [Fact]
    public async Task PinningAndUnpinning_IsKeptInTheSettings()
    {
        _store.Add("Spooler").Add("Audiosrv");
        await LooksAsync();

        _pinned.SetPinned([_catalog.Services["Spooler"]], true);
        _pinned.SetPinned([_catalog.Services["Spooler"]], true);
        _pinned.SetPinned([_catalog.Services["Audiosrv"]], true);

        Assert.Equal(["Spooler", "Audiosrv"], _settings.Current.PinnedServices);
        Assert.True(_pinned.IsPinned(_catalog.Services["Spooler"]));

        _pinned.SetPinned([_catalog.Services["Spooler"]], false);

        Assert.Equal(["Audiosrv"], _settings.Current.PinnedServices);
        Assert.False(_pinned.IsPinned(_catalog.Services["Spooler"]));
    }

    [Fact]
    public async Task TheServiceOfOneUser_StaysPinned_ThoughItsNameIsAnotherOneAfterTheNextSignIn()
    {
        _store.Add("cbdhsvc_3a4f1", isPerUser: true);
        await LooksAsync();
        _pinned.SetPinned([_catalog.Services["cbdhsvc_3a4f1"]], true);

        _store.Remove("cbdhsvc_3a4f1");
        _store.Add("cbdhsvc_77c02", isPerUser: true);
        await LooksAsync();

        Assert.Equal(["cbdhsvc"], _settings.Current.PinnedServices);
        Assert.Equal(["cbdhsvc_77c02"], _pinned.Services.Select(service => service.Name));
    }

    [Fact]
    public async Task NotRunning_AreThoseThatStartWithWindows_AndAreStoppedWithoutAReason()
    {
        _store.Add("Up").Add("Down", ServiceState.Stopped).Add("OnDemand", ServiceState.Stopped, StartupType.Manual)
            .Add("Off", ServiceState.Stopped, StartupType.Disabled).Add("Triggered", ServiceState.Stopped, hasTriggers: true).Add("NotPinned", ServiceState.Stopped)
            // Right after Windows started, which is when an app that starts with it looks for the first time.
            .Add("NotYet", ServiceState.Stopped, StartupType.AutomaticDelayed, isYetToStart: true);
        Pin("Up", "Down", "OnDemand", "Off", "Triggered", "NotYet");

        await LooksAsync();

        Assert.Equal(["Down"], _pinned.NotRunning.Select(service => service.Name));
    }

    [Fact]
    public async Task APinnedServiceThatStops_IsReported_OnceItStaysStopped_AndAgainWhenItRuns()
    {
        _store.Add("Spooler", displayName: "Print Spooler").Add("Other");
        Pin("Spooler");
        await LooksAsync();

        _store.Set("Spooler", ServiceState.Stopped);
        _store.Set("Other", ServiceState.Stopped);
        await LooksAsync();
        Assert.Empty(_notifier.Shown);

        await LooksAsync(3);
        Assert.Equal(["Stopped Print Spooler"], _notifier.Shown);

        _store.Set("Spooler", ServiceState.Starting);
        await LooksAsync();
        Assert.Single(_notifier.Shown);

        _store.Set("Spooler", ServiceState.Running);
        await LooksAsync(3);
        Assert.Equal(["Stopped Print Spooler", "RunsAgain Print Spooler"], _notifier.Shown);
    }

    [Fact]
    public async Task AServiceThatIsRestarted_IsNoNews()
    {
        _store.Add("Spooler");
        Pin("Spooler");
        await LooksAsync();

        _store.Set("Spooler", ServiceState.Stopped);
        await LooksAsync();
        _store.Set("Spooler", ServiceState.Running);
        await LooksAsync(3);

        Assert.Empty(_notifier.Shown);
    }

    [Fact]
    public async Task WhatTheUserStopsHere_IsNoNews()
    {
        _store.Add("Spooler");
        Pin("Spooler");
        await LooksAsync();

        _commands.BusyWith.Add("Spooler");
        _store.Set("Spooler", ServiceState.Stopping);
        await LooksAsync();
        _store.Set("Spooler", ServiceState.Stopped);
        await LooksAsync();
        _commands.BusyWith.Clear();
        await LooksAsync(3);

        Assert.Empty(_notifier.Shown);
    }

    /// <summary>The app gives up waiting for a service at some point, and says that it may still get there.</summary>
    [Fact]
    public async Task WhatTheUserStopsHere_IsNoNews_AlsoWhenItTakesLongerThanTheAppWaits()
    {
        _store.Add("Spooler");
        Pin("Spooler");
        await LooksAsync();

        _commands.BusyWith.Add("Spooler");
        _store.Set("Spooler", ServiceState.Stopping);
        await LooksAsync();
        _commands.BusyWith.Clear();
        await LooksAsync();
        _store.Set("Spooler", ServiceState.Stopped);
        await LooksAsync(3);
        Assert.Empty(_notifier.Shown);

        // From the next start on it is watched again.
        _store.Set("Spooler", ServiceState.Running);
        await LooksAsync();
        _store.Set("Spooler", ServiceState.Stopped);
        await LooksAsync(3);
        Assert.Equal(["Stopped Spooler service"], _notifier.Shown);
    }

    /// <summary>A command can take minutes, above all while Windows asks for administrator rights.</summary>
    [Fact]
    public async Task AServiceThatStops_WhileTheUserHasSomethingDoneToAnotherOne_IsReported()
    {
        _store.Add("Spooler").Add("Other");
        Pin("Spooler");
        await LooksAsync();

        _commands.BusyWith.Add("Other");
        _store.Set("Spooler", ServiceState.Stopped);
        await LooksAsync(2);
        Assert.Equal(["Stopped Spooler service"], _notifier.Shown);

        _commands.BusyWith.Clear();
        _store.Set("Spooler", ServiceState.Running);
        await LooksAsync();
        Assert.Equal(["Stopped Spooler service", "RunsAgain Spooler service"], _notifier.Shown);
    }

    [Fact]
    public async Task AReportedService_ThatTheUserStartsHere_IsReportedOnceItRuns_HoweverLongThatTakes()
    {
        _store.Add("Spooler");
        Pin("Spooler");
        await LooksAsync();
        _store.Set("Spooler", ServiceState.Stopped);
        await LooksAsync(2);

        _commands.BusyWith.Add("Spooler");
        await LooksAsync(2);
        _store.Set("Spooler", ServiceState.Running);
        await LooksAsync();

        Assert.Equal(["Stopped Spooler service", "RunsAgain Spooler service"], _notifier.Shown);
    }

    [Fact]
    public async Task AServiceThatWasStoppedAllAlong_IsNoNews()
    {
        _store.Add("Spooler", ServiceState.Stopped);
        Pin("Spooler");

        await LooksAsync(3);

        Assert.Empty(_notifier.Shown);
    }

    [Fact]
    public async Task APausedService_IsNotReportedAsStopped()
    {
        _store.Add("Player", canPause: true);
        Pin("Player");
        await LooksAsync();

        _store.Set("Player", ServiceState.Paused);
        await LooksAsync(3);

        Assert.Empty(_notifier.Shown);
    }

    [Fact]
    public async Task Changed_IsRaisedForPinnedServicesOnly()
    {
        _store.Add("Spooler").Add("Other");
        Pin("Spooler");
        await LooksAsync();
        _changes = 0;

        _store.Set("Other", ServiceState.Stopped);
        await LooksAsync();
        Assert.Equal(0, _changes);

        _store.Set("Spooler", ServiceState.Stopped);
        await LooksAsync();
        Assert.Equal(1, _changes);
    }
}
