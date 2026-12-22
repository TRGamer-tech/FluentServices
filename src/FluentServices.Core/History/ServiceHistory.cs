using System.Globalization;
using FluentServices.Services;

namespace FluentServices.History;

/// <summary>What Windows wrote down about its services.</summary>
public interface IServiceHistory
{
    /// <summary>The newest events, the newest first.</summary>
    /// <param name="most">No more events than this.</param>
    /// <param name="since">None before this; null for all that Windows kept.</param>
    /// <param name="service">Only the events of this service; null for those of all.</param>
    /// <exception cref="HistoryUnavailableException">The event log cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellation"/> was asked for.</exception>
    IReadOnlyList<ServiceEvent> GetEvents(int most, DateTimeOffset? since = null, ServiceInfo? service = null, CancellationToken cancellation = default);
}

/// <summary>Reads the System log, which every user may read.</summary>
public sealed class ServiceHistory(IEventLog log) : IServiceHistory
{
    /// <summary>
    /// How many entries are looked through for those of one service. The System log usually has some
    /// ten thousand about services; where it was made far larger, the search has to end somewhere.
    /// </summary>
    internal const int MostSearched = 100_000;

    public IReadOnlyList<ServiceEvent> GetEvents(int most, DateTimeOffset? since = null, ServiceInfo? service = null, CancellationToken cancellation = default)
    {
        var events = new List<ServiceEvent>();
        foreach (LogRecord record in log.Read(ServiceEvent.Log, Query(since)).Take(MostSearched))
        {
            cancellation.ThrowIfCancellationRequested();
            if (ServiceEvent.From(record) is not { } e || (service is not null && !e.IsAbout(service))) continue;

            events.Add(e);
            if (events.Count == most) break;
        }
        return events;
    }

    /// <summary>
    /// Leaves the source, the numbers and the time to Windows. Which service an event is about is
    /// not for a query: some events name it only in their binary part, others by its other name.
    /// </summary>
    internal static string Query(DateTimeOffset? since)
    {
        string query = $"Provider[@Name='{ServiceEvent.Source}'] and EventID >= {ServiceEvent.FirstId} and EventID <= {ServiceEvent.LastId}";
        if (since is { } time) query += $" and TimeCreated[@SystemTime >= '{time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)}']";
        return $"*[System[{query}]]";
    }
}
