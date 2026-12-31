using FluentServices.History;
using FluentServices.Services;
using FluentServices.Settings;
using FluentServices.Tests.Support;
using FluentServices.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace FluentServices.Tests.ViewModels;

public sealed class DashboardViewModelTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly TempFolder _folder = new();
    private readonly FakeServiceStore _store = new();
    private readonly FakeServiceHistory _history = new();
    private readonly RecordingNavigator _navigator = new();
    private readonly FakeTimeProvider _time = new(Now);
    private readonly SettingsStore _settings;
    private readonly ServiceCatalog _catalog;
    private readonly PinnedServices _pinned;
    private readonly DashboardViewModel _dashboard;

    public DashboardViewModelTests()
    {
        _settings = new SettingsStore(_folder.Paths);
        _catalog = new ServiceCatalog(_store, new FakeServicePrograms(), TimeProvider.System);
        _pinned = new PinnedServices(_settings, _catalog, new ScriptedCommands(), new RecordingNotifier());
        _dashboard = new DashboardViewModel(_catalog, _pinned, _history, _navigator, new InlineUiThread(), _time);
    }

    public void Dispose()
    {
        _dashboard.Dispose();
        _pinned.Dispose();
        _catalog.Dispose();
        _settings.Dispose();
        _folder.Dispose();
    }

    private static ServiceEvent Event(ServiceEventKind kind, double hoursAgo, string name = "Spooler") => new(Now.AddHours(-hoursAgo), 7034, kind, name + " service", name, []);

    [Fact]
    public async Task BeforeTheServicesAreRead_NoZerosAreShown()
    {
        await _dashboard.ShowAsync();
        Assert.False(_dashboard.HasFigures);

        _store.Add("A");
        await _catalog.LookAsync();
        Assert.True(_dashboard.HasFigures);
    }

    [Fact]
    public async Task TheFigures_CountWhatThereIs()
    {
        _store.Add("Up").Add("Fallen", ServiceState.Stopped).Add("OnDemand", ServiceState.Stopped, StartupType.Manual).Add("Triggered", ServiceState.Stopped, hasTriggers: true);
        _settings.Update(settings => settings with { PinnedServices = ["Up", "Fallen"] });
        _history.Events.AddRange([Event(ServiceEventKind.Crashed, 1), Event(ServiceEventKind.Started, 2), Event(ServiceEventKind.CouldNotStart, 3), Event(ServiceEventKind.Crashed, 24 * 8)]);
        await _catalog.LookAsync();

        await _dashboard.ShowAsync();

        Assert.Equal((4, 1, "2"), (_dashboard.Total, _dashboard.NotRunningCount, _dashboard.ProblemText));
        Assert.Equal(["Fallen"], _dashboard.NotRunning.Select(line => line.Name));
        Assert.Equal(["Fallen", "Up"], _dashboard.Pinned.Select(line => line.Name));
        Assert.Equal("Dashboard.Pinned.SomeStopped", _dashboard.PinnedNote);
        Assert.Equal(3, _dashboard.Log.Count);
    }

    [Fact]
    public async Task WithNothingPinned_TheDashboardSaysHowToPin()
    {
        _store.Add("Up");
        await _catalog.LookAsync();

        await _dashboard.ShowAsync();

        Assert.True(_dashboard.NothingPinned);
        Assert.Equal(("-", "Dashboard.Pinned.None"), (_dashboard.PinnedText, _dashboard.PinnedNote));
    }

    [Theory]
    [InlineData(LogFilter.All, 3)]
    [InlineData(LogFilter.Problems, 1)]
    [InlineData(LogFilter.Changes, 2)]
    public async Task TheLog_IsNarrowedToProblemsOrChanges(LogFilter filter, int expected)
    {
        _history.Events.AddRange([Event(ServiceEventKind.Crashed, 1), Event(ServiceEventKind.Started, 2), Event(ServiceEventKind.Installed, 3)]);
        await _dashboard.ShowAsync();

        _dashboard.Filter = filter;

        Assert.Equal(expected, _dashboard.Log.Count);
    }

    [Fact]
    public async Task WhenAServiceChanges_OnlyWhatIsNewInTheLogIsRead_AndNothingShowsTwice()
    {
        _store.Add("Spooler");
        _history.Events.Add(Event(ServiceEventKind.Started, 5));
        await _catalog.LookAsync();
        await _dashboard.ShowAsync();

        _store.Set("Spooler", ServiceState.Stopped);
        _history.Events.Add(Event(ServiceEventKind.Crashed, 0));
        await _catalog.LookAsync();
        Assert.Equal(["Spooler"], _dashboard.NotRunning.Select(line => line.Name));
        _time.Advance(DashboardViewModel.RefreshDelay);
        await _dashboard.PendingRefresh;

        Assert.Equal([Now - DashboardViewModel.Period, Now.AddHours(-5)], _history.Requests.Select(request => request.Since));
        Assert.Equal([ServiceEventKind.Crashed, ServiceEventKind.Started], _dashboard.Log.Select(entry => entry.Kind));
    }

    /// <summary>Somebody who travels expects the times of where they are, not of where the app was started.</summary>
    [Fact]
    public async Task EveryReadOfTheLog_AsksForTheTimeZoneAgain()
    {
        TimeZoneInfo before = TimeZoneInfo.Local;

        await _dashboard.ShowAsync();

        Assert.NotSame(before, TimeZoneInfo.Local);
    }

    [Fact]
    public async Task OffScreen_TheLogIsLeftAlone()
    {
        _store.Add("Spooler");
        await _catalog.LookAsync();
        await _dashboard.ShowAsync();
        _dashboard.Hide();

        _store.Set("Spooler", ServiceState.Stopped);
        await _catalog.LookAsync();
        _time.Advance(DashboardViewModel.RefreshDelay);

        Assert.Single(_history.Requests);
        Assert.Empty(_dashboard.NotRunning);

        await _dashboard.ShowAsync();
        Assert.Single(_dashboard.NotRunning);
    }

    [Fact]
    public async Task AnEntry_LeadsToItsService_AsLongAsThereIsOne()
    {
        _store.Add("Spooler", displayName: "Print Spooler");
        _history.Events.AddRange([Event(ServiceEventKind.Crashed, 1), Event(ServiceEventKind.Crashed, 2, "Removed"), new(Now.AddHours(-3), 7011, ServiceEventKind.DidNotAnswer, "Print Spooler", "", [])]);
        await _catalog.LookAsync();
        await _dashboard.ShowAsync();

        foreach (LogEntry entry in _dashboard.Log) _dashboard.ShowService(entry.Name);

        Assert.Equal(["Spooler", "Spooler"], _navigator.Shown);
        Assert.Equal(["Print Spooler", "Removed service", "Print Spooler"], _dashboard.Log.Select(entry => entry.DisplayName));
    }

    [Fact]
    public async Task ALogThatCannotBeRead_IsReported_UntilItCan()
    {
        _store.Add("A");
        await _catalog.LookAsync();
        _history.Unreadable = true;
        await _dashboard.ShowAsync();
        Assert.Equal("Details.History.Unavailable", _dashboard.Problem);
        Assert.Equal(1, _dashboard.Total);
        Assert.Equal(("-", ""), (_dashboard.ProblemText, _dashboard.ProblemNote));
        Assert.False(_dashboard.LogIsEmpty);

        _history.Unreadable = false;
        await _dashboard.LoadAsync();
        Assert.False(_dashboard.HasProblem);
        Assert.Equal("0", _dashboard.ProblemText);
        Assert.True(_dashboard.LogIsEmpty);

        _history.Unreadable = true;
        await _dashboard.LoadAsync();
        Assert.False(_dashboard.LogIsEmpty);
    }

    [Fact]
    public async Task WhileTheLogIsRead_NothingIsSaidAboutIt_AndWhatWasThereStays()
    {
        _store.Add("Spooler");
        await _catalog.LookAsync();
        _history.Events.Add(Event(ServiceEventKind.Crashed, 1));
        var shown = new List<(string Problems, bool SaysEmpty, int Entries)>();
        _history.Reading = () =>
        {
            // Whatever makes the page show itself meanwhile.
            _dashboard.Filter = LogFilter.Problems;
            _dashboard.Filter = LogFilter.All;
            shown.Add((_dashboard.ProblemText, _dashboard.LogIsEmpty, _dashboard.Log.Count));
        };

        await _dashboard.ShowAsync();
        await _dashboard.LoadAsync();

        Assert.Equal([("-", false, 0), ("1", false, 1)], shown);
        Assert.Single(_dashboard.Log);
    }
}
