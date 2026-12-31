using System.Security;
using FluentServices.History;
using FluentServices.Services;

namespace FluentServices.Tests.Support;

/// <summary>
/// The System log in memory: the newest record comes first, and records are only read as far as the
/// caller enumerates. Queries are recorded, not evaluated.
/// </summary>
public sealed class FakeEventLog : IEventLog
{
    private readonly List<LogRecord> _records = [];

    /// <summary>Makes reading fail the way an unreadable log does.</summary>
    public bool Unreadable { get; set; }

    public List<(string Log, string Query)> Queries { get; } = [];

    /// <summary>How many records readers have taken so far.</summary>
    public int RecordsRead { get; private set; }

    /// <summary>Adds records in the order they were written.</summary>
    public FakeEventLog Write(params LogRecord[] records)
    {
        _records.AddRange(records);
        return this;
    }

    public IEnumerable<LogRecord> Read(string log, string query)
    {
        Queries.Add((log, query));
        if (Unreadable) throw new HistoryUnavailableException(log, new UnauthorizedAccessException("Access is denied."));

        foreach (LogRecord record in Enumerable.Reverse(_records))
        {
            RecordsRead++;
            yield return record;
        }
    }
}

/// <summary>A history that holds whatever events a test puts into it, for whichever service is asked for.</summary>
public sealed class FakeServiceHistory : IServiceHistory
{
    public List<ServiceEvent> Events { get; } = [];
    public bool Unreadable { get; set; }

    /// <summary>What each read asked for.</summary>
    public List<(DateTimeOffset? Since, string? Service)> Requests { get; } = [];

    /// <summary>Called while a read is under way, on the thread that reads.</summary>
    public Action? Reading { get; set; }

    public IReadOnlyList<ServiceEvent> GetEvents(int most, DateTimeOffset? since = null, ServiceInfo? service = null, CancellationToken cancellation = default)
    {
        lock (Requests) Requests.Add((since, service?.Name));
        Reading?.Invoke();
        if (Unreadable) throw new HistoryUnavailableException(ServiceEvent.Log, new UnauthorizedAccessException("Access is denied."));
        return [.. Events.Where(e => (since is null || e.Time >= since) && (service is null || e.IsAbout(service))).OrderByDescending(e => e.Time).Take(most)];
    }
}

/// <summary>Entries of the Service Control Manager, rendered the way Windows does it.</summary>
public static class ScmRecords
{
    public static LogRecord Create(int id, DateTimeOffset time, string[] parameters, string binaryText = "", int level = 2)
    {
        string data = string.Concat(parameters.Select((value, index) => $"<Data Name='param{index + 1}'>{SecurityElement.Escape(value)}</Data>"));
        string binary = binaryText.Length == 0 ? "" : $"<Binary>{Convert.ToHexString(System.Text.Encoding.Unicode.GetBytes(binaryText + "\0"))}</Binary>";
        return LogRecord.FromXml(
            "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System>"
            + "<Provider Name='Service Control Manager' Guid='{555908d1-a6d7-4695-8e1e-26931d2012f4}' EventSourceName='Service Control Manager'/>"
            + $"<EventID Qualifiers='49152'>{id}</EventID><Version>0</Version><Level>{level}</Level><Task>0</Task><Opcode>0</Opcode>"
            + $"<Keywords>0x8080000000000000</Keywords><TimeCreated SystemTime='{time.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'}'/><EventRecordID>1</EventRecordID>"
            + $"<Correlation/><Execution ProcessID='700' ThreadID='800'/><Channel>System</Channel><Computer>PC</Computer><Security/></System><EventData>{data}{binary}</EventData></Event>");
    }
}
