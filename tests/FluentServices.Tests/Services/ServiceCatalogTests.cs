using FluentServices.Services;
using FluentServices.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace FluentServices.Tests.Services;

public sealed class ServiceCatalogTests : IDisposable
{
    private readonly FakeServiceStore _store = new();
    private readonly FakeTimeProvider _time = new();
    private readonly ServiceCatalog _catalog;
    private readonly List<ServicesChangedEventArgs> _changes = [];

    // Counts the looks that are over; the tests wait for one instead of for the clock.
    private readonly SemaphoreSlim _looks = new(0);

    public ServiceCatalogTests()
    {
        _catalog = new ServiceCatalog(_store, new FakeServicePrograms(), _time);
        _catalog.Changed += (_, change) => _changes.Add(change);
        _catalog.Looked += (_, _) => _looks.Release();
    }

    public void Dispose() => _catalog.Dispose();

    private async Task LookFinishedAsync()
    {
        Assert.True(await _looks.WaitAsync(TimeSpan.FromSeconds(30)), "The catalog did not look at the services.");
        // The next look is planned right after the last listener was told.
        await _catalog.LookAsync();
        await _looks.WaitAsync();
    }

    private void NoLookIsUnderWay() => Assert.False(_looks.Wait(TimeSpan.FromMilliseconds(100)), "The catalog looked at the services too early.");

    [Fact]
    public async Task TheFirstLook_ReadsHowEveryServiceIsSetUp()
    {
        _store.Add("Spooler", displayName: "Print Spooler", description: "Prints.", commandLine: @"C:\Windows\System32\spoolsv.exe");

        await _catalog.LookAsync();

        ServiceInfo spooler = Assert.Single(_catalog.Services).Value;
        Assert.Equal(("Spooler", "Print Spooler", ServiceState.Running, StartupType.Automatic), (spooler.Name, spooler.DisplayName, spooler.State, spooler.Startup));
        Assert.Equal("Prints.", spooler.Configuration.Description);
        Assert.Equal(@"C:\Windows\System32\spoolsv.exe", spooler.Program.File);
        Assert.True(spooler.Program.IsFromMicrosoft);
        Assert.Same(spooler, _catalog.Services["SPOOLER"]);
    }

    /// <summary>The list shows nothing before the first look is over, so the services do not wait for each other.</summary>
    [Fact]
    public async Task TheFirstLook_AsksAboutSeveralServicesAtATime()
    {
        _store.Add("A").Add("B");
        var programs = new AnswersTwoAtOnce();
        using var catalog = new ServiceCatalog(_store, programs, _time) { SideBySide = 2 };

        await catalog.LookAsync();

        Assert.True(programs.AskedTogether, "The second service was only asked about once the first one had answered.");
        Assert.Equal(["A.exe", "B.exe"], new[] { "A", "B" }.Select(name => catalog.Services[name].Program.File));
    }

    /// <summary>Answers for a service once it is asked about another one as well.</summary>
    private sealed class AnswersTwoAtOnce : IServicePrograms
    {
        private readonly Barrier _bothAsked = new(2);

        public bool AskedTogether { get; private set; }

        public ServiceProgram Find(string service, string commandLine)
        {
            if (_bothAsked.SignalAndWait(TimeSpan.FromSeconds(10))) AskedTogether = true;
            return new ServiceProgram(service + ".exe", "Somebody");
        }
    }

    [Fact]
    public async Task LaterLooks_AskOnlyWhatTheServicesAreDoing()
    {
        _store.Add("A").Add("B");
        await _catalog.LookAsync();
        ServiceInfo a = _catalog.Services["A"], b = _catalog.Services["B"];

        _store.Set("B", ServiceState.Stopped);
        await _catalog.LookAsync();

        Assert.Equal(2, _store.ConfigurationsRead);
        Assert.Same(a, _catalog.Services["A"]);
        Assert.Equal(ServiceState.Stopped, _catalog.Services["B"].State);
        Assert.Same(b, _changes[^1].Before["B"]);
        Assert.Equal(2, _changes.Count);
    }

    [Fact]
    public async Task WithoutAChange_NobodyIsBothered()
    {
        _store.Add("A");
        await _catalog.LookAsync();
        IReadOnlyDictionary<string, ServiceInfo> before = _catalog.Services;

        await _catalog.LookAsync();
        await _catalog.ReloadAsync();

        Assert.Single(_changes);
        Assert.Same(before, _catalog.Services);
        Assert.Equal(3, _looks.CurrentCount);
    }

    [Fact]
    public async Task AServiceThatIsInstalledOrRemoved_ComesAndGoes()
    {
        _store.Add("A");
        await _catalog.LookAsync();

        _store.Add("New", ServiceState.Stopped, StartupType.Manual);
        _store.Remove("A");
        await _catalog.LookAsync();

        Assert.Equal(["New"], _catalog.Services.Keys);
        Assert.Equal(StartupType.Manual, _catalog.Services["New"].Startup);
    }

    /// <summary>Installers say what a service is for, and that it is to start delayed, a moment after they made it.</summary>
    [Fact]
    public async Task HowANewServiceIsSetUp_IsReadOnceMore_AtTheNextLook()
    {
        _store.Add("Old");
        await _catalog.LookAsync();
        _store.Add("New");
        await _catalog.LookAsync();
        Assert.Equal(StartupType.Automatic, _catalog.Services["New"].Startup);
        _store.Configure("New", setup => setup with { Startup = StartupType.AutomaticDelayed, Description = "Said later." });

        await _catalog.LookAsync();
        Assert.Equal((StartupType.AutomaticDelayed, "Said later."), (_catalog.Services["New"].Startup, _catalog.Services["New"].Configuration.Description));
        Assert.Equal(3, _store.ConfigurationsRead);

        // And that is that: from now on it is a service like any other.
        await _catalog.LookAsync();
        Assert.Equal(3, _store.ConfigurationsRead);
    }

    [Fact]
    public async Task HowAServiceIsSetUp_IsReadAgainOnRequest()
    {
        _store.Add("A");
        await _catalog.LookAsync();
        _store.Configure("A", configuration => configuration with { Startup = StartupType.Disabled });

        await _catalog.LookAsync();
        Assert.Equal(StartupType.Automatic, _catalog.Services["A"].Startup);

        await _catalog.ReloadAsync();
        Assert.Equal(StartupType.Disabled, _catalog.Services["A"].Startup);
    }

    [Fact]
    public async Task AServiceWindowsKeepsToItself_IsListedAllTheSame()
    {
        _store.Add("Secret").Hide("Secret");

        await _catalog.LookAsync();

        Assert.False(_catalog.Services["Secret"].Configuration.IsReadable);
        Assert.Equal(ServiceState.Running, _catalog.Services["Secret"].State);
    }

    [Fact]
    public async Task WhenTheServicesCannotBeRead_WhatWasKnownStays_AndTheTroubleIsToldOnce()
    {
        _store.Add("A");
        await _catalog.LookAsync();

        _store.ListingFails = 1722;
        await _catalog.LookAsync();
        await _catalog.LookAsync();

        Assert.NotNull(_catalog.Problem);
        Assert.Equal(["A"], _catalog.Services.Keys);
        Assert.Equal(2, _changes.Count);

        _store.ListingFails = null;
        await _catalog.LookAsync();

        Assert.Null(_catalog.Problem);
        Assert.Equal(3, _changes.Count);
    }

    [Fact]
    public async Task OneListenerInTrouble_DoesNotKeepTheNewsFromTheOthers()
    {
        int told = 0;
        using var catalog = new ServiceCatalog(_store, new FakeServicePrograms(), _time);
        catalog.Changed += (_, _) => throw new InvalidOperationException("in trouble");
        catalog.Changed += (_, _) => told++;
        _store.Add("A");

        await catalog.LookAsync();

        Assert.Equal(1, told);
    }

    [Fact]
    public async Task WhileAWindowIsOpen_ItLooksEveryTwoSeconds_AndEveryTenWithoutOne()
    {
        _store.Add("A");
        _catalog.Start();
        _time.Advance(TimeSpan.Zero);
        await LookFinishedAsync();

        await PassesAsync(ServiceCatalog.WatchedPace);

        _catalog.IsWatched = false;
        await PassesAsync(ServiceCatalog.WatchedPace); // planned before the window closed
        await PassesAsync(ServiceCatalog.UnwatchedPace);
    }

    [Fact]
    public async Task WhoOpensTheWindow_SeesHowThingsAreNow()
    {
        _store.Add("A");
        _catalog.Start();
        _catalog.IsWatched = false;
        _time.Advance(TimeSpan.Zero);
        await LookFinishedAsync();

        _catalog.IsWatched = true;
        _time.Advance(TimeSpan.Zero);

        await LookFinishedAsync();
    }

    [Fact]
    public async Task ADisposedCatalog_LooksNoMore()
    {
        _store.Add("A");
        _catalog.Start();
        _time.Advance(TimeSpan.Zero);
        await LookFinishedAsync();
        int listings = _store.Listings;

        _catalog.Dispose();
        _time.Advance(TimeSpan.FromMinutes(1));

        NoLookIsUnderWay();
        Assert.Equal(listings, _store.Listings);
    }

    /// <summary>The next look comes when this time has passed, and not before.</summary>
    private async Task PassesAsync(TimeSpan pace)
    {
        // The timer is set by the look that has just finished, on a thread of its own.
        await Task.Delay(50);
        _time.Advance(pace - TimeSpan.FromMilliseconds(1));
        NoLookIsUnderWay();
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.True(await _looks.WaitAsync(TimeSpan.FromSeconds(30)), $"The catalog did not look again after {pace}.");
    }
}
