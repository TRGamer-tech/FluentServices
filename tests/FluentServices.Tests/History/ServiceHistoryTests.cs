using FluentServices.History;
using FluentServices.Services;
using FluentServices.Tests.Support;

namespace FluentServices.Tests.History;

public class ServiceHistoryTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 20, 8, 30, 0, TimeSpan.Zero);
    private static readonly ServiceInfo Spooler = new(new ServiceStatus("Spooler", "Print Spooler", ServiceState.Running), ServiceConfiguration.Unreadable, ServiceProgram.Unknown);

    private readonly FakeEventLog _log = new();

    private static LogRecord Crash(string service, int minute) => ScmRecords.Create(7034, Start.AddMinutes(minute), [service, "1"]);

    [Fact]
    public void TheNewestEvents_ComeFirst_AndNoMoreAreReadThanWanted()
    {
        _log.Write([.. Enumerable.Range(0, 10).Select(minute => Crash("Print Spooler", minute))]);

        IReadOnlyList<ServiceEvent> events = new ServiceHistory(_log).GetEvents(3);

        Assert.Equal([9, 8, 7], events.Select(e => (e.Time - Start).Minutes));
        Assert.Equal(3, _log.RecordsRead);
    }

    [Fact]
    public void ForOneService_TheEventsOfTheOthers_AreLeftOut()
    {
        _log.Write(Crash("Print Spooler", 0), Crash("Windows Update", 1), Crash("Spooler", 2));

        Assert.Equal(2, new ServiceHistory(_log).GetEvents(10, service: Spooler).Count);
        Assert.Equal(3, new ServiceHistory(_log).GetEvents(10).Count);
    }

    [Fact]
    public void TheQuery_NamesTheSourceTheNumbersAndTheTime()
    {
        new ServiceHistory(_log).GetEvents(1, new DateTimeOffset(2026, 12, 20, 9, 30, 0, TimeSpan.FromHours(1)));

        Assert.Equal(
            ("System", "*[System[Provider[@Name='Service Control Manager'] and EventID >= 7000 and EventID <= 7046 and TimeCreated[@SystemTime >= '2026-12-20T08:30:00.000Z']]]"),
            Assert.Single(_log.Queries));
        Assert.DoesNotContain("TimeCreated", ServiceHistory.Query(since: null));
    }

    [Fact]
    public void AReadNobodyWaitsForAnyMore_Ends()
    {
        _log.Write(Crash("Print Spooler", 0));

        Assert.Throws<OperationCanceledException>(() => new ServiceHistory(_log).GetEvents(1, cancellation: new CancellationToken(canceled: true)));
    }
}
