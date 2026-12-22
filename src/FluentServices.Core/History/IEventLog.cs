namespace FluentServices.History;

/// <summary>
/// The Windows event log, as far as this app uses it. It exists so that everything built on the
/// log can be tested without Windows; <see cref="WindowsEventLog"/> is the real one.
/// </summary>
public interface IEventLog
{
    /// <summary>
    /// Reads the records an XPath query selects, the newest first. They are read as the result is
    /// enumerated, so a caller that stops early does not pay for the rest.
    /// </summary>
    /// <exception cref="HistoryUnavailableException">The log cannot be read; thrown while enumerating.</exception>
    IEnumerable<LogRecord> Read(string log, string query);
}

/// <summary>An event log could not be read: it does not exist, access was denied, or Windows rejected the query.</summary>
public sealed class HistoryUnavailableException : Exception
{
    public HistoryUnavailableException(string log, Exception inner)
        : base($"The event log '{log}' could not be read: {inner.Message}", inner)
    {
    }
}
