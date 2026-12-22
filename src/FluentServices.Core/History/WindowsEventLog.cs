using System.Diagnostics.Eventing.Reader;
using System.Xml;
using Serilog;

namespace FluentServices.History;

/// <summary>The event log of this computer. The only code in the app that talks to it.</summary>
public sealed class WindowsEventLog : IEventLog
{
    public IEnumerable<LogRecord> Read(string log, string query)
    {
        using var reader = Open(log, query);
        while (Next(reader, log) is { } record)
        {
            LogRecord? converted;
            using (record) converted = Convert(record);
            if (converted is not null) yield return converted;
        }
    }

    private static EventLogReader Open(string log, string query)
    {
        try
        {
            return new EventLogReader(new EventLogQuery(log, PathType.LogName, query) { ReverseDirection = true });
        }
        catch (Exception ex) when (IsLogFailure(ex))
        {
            throw new HistoryUnavailableException(log, ex);
        }
    }

    private static EventRecord? Next(EventLogReader reader, string log)
    {
        try
        {
            return reader.ReadEvent();
        }
        catch (Exception ex) when (IsLogFailure(ex))
        {
            throw new HistoryUnavailableException(log, ex);
        }
    }

    /// <summary>Null for a record that cannot be read: one damaged record must not hide the rest of the log.</summary>
    private static LogRecord? Convert(EventRecord record)
    {
        try
        {
            return LogRecord.FromXml(record.ToXml());
        }
        catch (Exception ex) when (ex is EventLogException or XmlException or FormatException)
        {
            Log.Warning(ex, "A record of the event log was skipped because it could not be read");
            return null;
        }
    }

    private static bool IsLogFailure(Exception ex) => ex is EventLogException or UnauthorizedAccessException;
}
