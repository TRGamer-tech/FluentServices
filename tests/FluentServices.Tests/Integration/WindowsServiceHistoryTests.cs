using FluentServices.History;
using FluentServices.Services;
using FluentServices.TestService;
using Xunit.Abstractions;

namespace FluentServices.Tests.Integration;

/// <summary>What Windows really writes down about a service, read back the way the app reads it.</summary>
public sealed class WindowsServiceHistoryTests(ITestOutputHelper output) : IDisposable
{
    private readonly WindowsServices _windows = new();
    private readonly WindowsServiceStore _store = new();
    private readonly ServiceHistory _history = new(new WindowsEventLog());

    public void Dispose() => _windows.Dispose();

    [SkippableFact]
    public void WhatGoesWrongWithAService_AndWhatIsChangedAboutIt_IsInItsHistory()
    {
        SkipWithoutRights();
        string name = _windows.Create("Has seen a lot");
        WindowsServices.Start(name, Does.Crash);
        WindowsServices.WaitFor(name, "STOPPED");
        WindowsServices.Start(name, Does.EndWithError(error: 5));
        WindowsServices.WaitFor(name, "STOPPED");
        _store.SetStartup(name, StartupType.Automatic);

        IReadOnlyList<ServiceEvent> events = HistoryOf(name, until: events =>
            events.Any(e => e.Kind == ServiceEventKind.EndedWithError) && events.Any(e => e.Kind == ServiceEventKind.StartupChanged));

        ServiceEvent installed = events.Single(e => e.Kind == ServiceEventKind.Installed);
        Assert.Contains(WindowsServices.ProgramFile, HistoryText.Detail(installed));
        ServiceEvent crashed = events.Single(e => e.Kind == ServiceEventKind.Crashed);
        Assert.Equal((7034, "1"), (crashed.EventId, crashed.Values[0]));
        ServiceEvent error = events.Single(e => e.Kind == ServiceEventKind.EndedWithError);
        Assert.Equal(7023, error.EventId);
        Assert.Contains(ServiceErrors.TextOf(5).TrimEnd('.'), HistoryText.Detail(error));
        Assert.True(events.Single(e => e.Kind == ServiceEventKind.StartupChanged).Name == name);
        Assert.Equal(events.OrderByDescending(e => e.Time), events);
        Assert.All(events, e => Assert.True(e.Time > DateTimeOffset.Now.AddMinutes(-10)));
    }

    /// <summary>
    /// Windows Server writes down every start and stop. Windows 11 does not, which was seen on the
    /// ARM64 build machine; the app says so where a history is empty.
    /// </summary>
    [SkippableFact]
    public void StartsAndStops_AreInTheHistory_WhereWindowsWritesThemDown()
    {
        SkipWithoutRights();
        using var windows = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        Skip.IfNot(windows?.GetValue("InstallationType") as string == "Server", "Only Windows Server writes down ordinary starts and stops.");
        string name = _windows.Create("Comes and goes");
        WindowsServices.Start(name);
        WindowsServices.Stop(name);

        IReadOnlyList<ServiceEvent> events = HistoryOf(name, until: events => events.Any(e => e.Kind == ServiceEventKind.Stopped));

        Assert.Equal([ServiceEventKind.Stopped, ServiceEventKind.Started, ServiceEventKind.Installed], events.Select(e => e.Kind));
    }

    /// <summary>The history of a service once it is as it should be: the log is a moment behind what happens.</summary>
    private IReadOnlyList<ServiceEvent> HistoryOf(string name, Func<IReadOnlyList<ServiceEvent>, bool> until)
    {
        var service = new ServiceInfo(_store.GetStatus(name), _store.GetConfiguration(name), ServiceProgram.Unknown);
        IReadOnlyList<ServiceEvent> events = [];
        for (int attempt = 0; attempt < 40; attempt++)
        {
            events = _history.GetEvents(100, DateTimeOffset.Now.AddHours(-1), service);
            if (until(events)) break;
            Thread.Sleep(250);
        }
        foreach (ServiceEvent e in events) output.WriteLine(e.ToString());
        return events;
    }

    private static void SkipWithoutRights() => Skip.IfNot(WindowsAccount.IsElevated, "Making a service needs administrator rights on Windows.");
}
