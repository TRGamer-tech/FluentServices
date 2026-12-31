using FluentServices.History;
using FluentServices.Services;
using FluentServices.Tests.Support;
using FluentServices.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace FluentServices.Tests.ViewModels;

public sealed class ServiceDetailsViewModelTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly TempFolder _folder = new();
    private readonly FakeServiceStore _store = new();
    private readonly FakeServiceHistory _history = new();
    private readonly ScriptedFilePicker _files = new();
    private readonly FakeClipboard _clipboard = new();
    private readonly ServiceCatalog _catalog;

    public ServiceDetailsViewModelTests() => _catalog = new ServiceCatalog(_store, new FakeServicePrograms(), TimeProvider.System);

    public void Dispose()
    {
        _catalog.Dispose();
        _folder.Dispose();
    }

    private async Task<ServiceDetailsViewModel> OpenAsync(string name)
    {
        await _catalog.ReloadAsync();
        var factory = new ServiceDetailsFactory(_store, _catalog, _history, _files, _clipboard, new FakeTimeProvider(Now));
        ServiceDetailsViewModel details = factory.Create(new ServiceRow(_catalog.Services[name]));
        await details.LoadAsync();
        return details;
    }

    private static ServiceEvent Event(ServiceEventKind kind, double daysAgo, string name = "Spooler") => new(Now.AddDays(-daysAgo), 7036, kind, name + " service", name, []);

    [Fact]
    public async Task WhatAServiceNeeds_AndWhatNeedsIt_IsListedWithItsState()
    {
        _store.Add("RpcSs", displayName: "RPC").Add("Spooler", dependsOn: ["RpcSs", "NotInstalled"]).Add("Fax", ServiceState.Stopped, displayName: "Fax", dependsOn: ["Spooler"]);

        using ServiceDetailsViewModel details = await OpenAsync("Spooler");

        Assert.Equal(["Text.DetailFormat", "NotInstalled"], details.DependsOn);
        Assert.Single(details.NeededBy);
    }

    [Theory]
    [InlineData("\"C:\\Tools\\tool.exe\"", "")]
    [InlineData(@"C:\Tools\tool.exe", "")]
    [InlineData("\"C:\\Tools\\tool.exe\" --service", "\"C:\\Tools\\tool.exe\" --service")]
    public async Task TheCommandLine_IsOnlyShownWhenItSaysMoreThanTheProgram(string commandLine, string shown)
    {
        _store.Add("Tool", commandLine: commandLine);

        using ServiceDetailsViewModel details = await OpenAsync("Tool");

        Assert.Equal(@"C:\Tools\tool.exe", details.ProgramFile);
        Assert.Equal(shown, details.CommandLine);
    }

    [Theory]
    [InlineData(HistoryPeriod.Today, 1)]
    [InlineData(HistoryPeriod.LastSevenDays, 2)]
    [InlineData(HistoryPeriod.LastThirtyDays, 3)]
    [InlineData(HistoryPeriod.Everything, 4)]
    public async Task TheHistory_ReachesBackAsFarAsChosen(HistoryPeriod period, int expected)
    {
        _store.Add("Spooler");
        _history.Events.AddRange([Event(ServiceEventKind.Started, 0.1), Event(ServiceEventKind.Stopped, 5), Event(ServiceEventKind.Started, 20), Event(ServiceEventKind.Stopped, 200), Event(ServiceEventKind.Stopped, 0, "Other")]);
        using ServiceDetailsViewModel details = await OpenAsync("Spooler");

        details.PeriodIndex = (int)period;
        await details.LoadHistoryAsync();

        Assert.Equal(expected, details.Entries.Count);
        Assert.Equal("Event.Started", details.Entries[0].Label);
    }

    /// <summary>Somebody who travels expects the times of where they are, not of where the app was started.</summary>
    [Fact]
    public async Task EveryReadOfTheHistory_AsksForTheTimeZoneAgain()
    {
        _store.Add("Spooler");
        using ServiceDetailsViewModel details = await OpenAsync("Spooler");
        TimeZoneInfo before = TimeZoneInfo.Local;

        await details.LoadHistoryAsync();

        Assert.NotSame(before, TimeZoneInfo.Local);
    }

    [Fact]
    public async Task AListThatLosesItsSelection_KeepsThePeriod()
    {
        _store.Add("Spooler");
        using ServiceDetailsViewModel details = await OpenAsync("Spooler");

        details.PeriodIndex = -1;

        Assert.Equal((int)HistoryPeriod.LastThirtyDays, details.PeriodIndex);
        Assert.True(details.ShowsNoHistory);
    }

    [Fact]
    public async Task ALogThatCannotBeRead_IsReported_AndTheRestIsThere()
    {
        _store.Add("Spooler").Add("Fax", dependsOn: ["Spooler"]);
        _history.Unreadable = true;

        using ServiceDetailsViewModel details = await OpenAsync("Spooler");

        Assert.Equal("Details.History.Unavailable", details.Problem);
        Assert.Single(details.NeededBy);
        Assert.False(details.IsLoading);
        Assert.False(details.ShowsNoHistory);

        _history.Unreadable = false;
        await details.LoadHistoryAsync();
        Assert.True(details.ShowsNoHistory);
    }

    [Fact]
    public async Task TheListedEvents_CanBeSavedAndCopied()
    {
        _store.Add("Spooler");
        _history.Events.Add(Event(ServiceEventKind.Stopped, 1));
        using ServiceDetailsViewModel details = await OpenAsync("Spooler");
        _files.Choice = _folder.File("history.csv");

        await details.ExportCsvCommand.ExecuteAsync(null);
        details.CopyCommand.Execute(null);

        Assert.Equal(["save csv Spooler_history"], _files.Asked);
        Assert.Equal(2, File.ReadAllLines(_files.Choice).Length);
        Assert.Contains("\tEvent.Stopped\t", _clipboard.Text);

        _clipboard.IsBusy = true;
        details.CopyCommand.Execute(null);
        Assert.Equal("Clipboard.Busy", details.Problem);
    }

    [Fact]
    public async Task WhatCouldNotBeSavedOrCopied_IsNoLongerReported_OnceItWorked()
    {
        _store.Add("Spooler");
        _history.Events.Add(Event(ServiceEventKind.Stopped, 1));
        using ServiceDetailsViewModel details = await OpenAsync("Spooler");

        _files.Choice = _folder.Path; // a folder, which no file can be written to
        await details.ExportCsvCommand.ExecuteAsync(null);
        Assert.NotNull(details.Problem);
        _files.Choice = _folder.File("history.csv");
        await details.ExportCsvCommand.ExecuteAsync(null);
        Assert.Null(details.Problem);

        _clipboard.IsBusy = true;
        details.CopyCommand.Execute(null);
        Assert.NotNull(details.Problem);
        _clipboard.IsBusy = false;
        details.CopyCommand.Execute(null);
        Assert.Null(details.Problem);
    }

    [Fact]
    public async Task CopyingAnEmptyHistory_LeavesTheClipboardAlone()
    {
        _store.Add("Spooler");
        using ServiceDetailsViewModel details = await OpenAsync("Spooler");
        _clipboard.SetText("copied before");

        details.CopyCommand.Execute(null);

        Assert.Equal("copied before", _clipboard.Text);
    }
}
