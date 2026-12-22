using FluentServices.Services;

namespace FluentServices.History;

/// <summary>What an entry of the event log says about a service.</summary>
public enum ServiceEventKind
{
    Started,
    Stopped,

    /// <summary>It got to another state than those two.</summary>
    StateChanged,

    /// <summary>It ended without having been asked to.</summary>
    Crashed,

    /// <summary>It ended and reported an error.</summary>
    EndedWithError,
    CouldNotStart,

    /// <summary>It did not answer Windows in time.</summary>
    DidNotAnswer,

    /// <summary>Its account could not be logged on.</summary>
    CouldNotLogOn,

    /// <summary>What Windows was to do after a failure did not work.</summary>
    RecoveryFailed,
    StartupChanged,
    Installed
}

/// <summary>One entry of the log in which Windows keeps what became of its services.</summary>
/// <param name="Service">What the entry calls the service: most use the name for people, some the other one.</param>
/// <param name="Name">The name that identifies the service, when the entry has that as well; otherwise empty.</param>
/// <param name="Values">What else the entry says, in the order <see cref="HistoryText.Detail"/> puts it into words.</param>
public sealed record ServiceEvent(DateTimeOffset Time, int EventId, ServiceEventKind Kind, string Service, string Name, ValueList<string> Values)
{
    /// <summary>Who writes these entries, and to which log.</summary>
    public const string Log = "System", Source = "Service Control Manager";

    /// <summary>The smallest and the largest number of the events this knows.</summary>
    internal const int FirstId = 7000, LastId = 7046;

    /// <summary>True for an event that somebody may want to do something about.</summary>
    public bool IsProblem => Kind is ServiceEventKind.Crashed or ServiceEventKind.EndedWithError or ServiceEventKind.CouldNotStart
        or ServiceEventKind.DidNotAnswer or ServiceEventKind.CouldNotLogOn or ServiceEventKind.RecoveryFailed;

    /// <summary>Whether this is about <paramref name="service"/>.</summary>
    public bool IsAbout(ServiceInfo service) =>
        Name.Length > 0
            ? Is(Name, service.Name)
            : Is(Service, service.DisplayName) || Is(Service, service.Name);

    /// <summary>Null for a record that is not about a single service, or not worth telling.</summary>
    public static ServiceEvent? From(LogRecord record)
    {
        if (record.Provider != Source) return null;

        // The names of the values are numbers for all but one of these events: param1, param2 and so on.
        string Param(int number) => record.Data.GetValueOrDefault("param" + number, "");

        (string name, ServiceState state) = NameIn(record.Binary);
        ServiceEvent Event(ServiceEventKind kind, string service, params string[] values) => new(record.Time, record.Id, kind, service, name, values);

        return record.Id switch
        {
            7000 => Event(ServiceEventKind.CouldNotStart, Param(1), Param(2)),
            7001 => Event(ServiceEventKind.CouldNotStart, Param(1), Param(3), Param(2)),
            7003 => Event(ServiceEventKind.CouldNotStart, Param(1), "", Param(2)),
            7009 or 7011 => Event(ServiceEventKind.DidNotAnswer, Param(2), Param(1)),
            7022 or 7043 or 7046 => Event(ServiceEventKind.DidNotAnswer, Param(1)),
            7023 or 7024 => Event(ServiceEventKind.EndedWithError, Param(1), Param(2)),
            7031 => Event(ServiceEventKind.Crashed, Param(1), Param(2), Param(5)),
            7034 => Event(ServiceEventKind.Crashed, Param(1), Param(2)),
            7032 => Event(ServiceEventKind.RecoveryFailed, Param(3), Param(4), Param(2)),
            7036 => state switch
            {
                ServiceState.Running => Event(ServiceEventKind.Started, Param(1)),
                ServiceState.Stopped => Event(ServiceEventKind.Stopped, Param(1)),
                // In the language of Windows, which is better than nothing.
                _ => Event(ServiceEventKind.StateChanged, Param(1), Param(2))
            },
            7038 or 7041 => Event(ServiceEventKind.CouldNotLogOn, Param(1), Param(3), Param(2)),
            7040 => Event(ServiceEventKind.StartupChanged, Param(1), Param(2), Param(3)) with { Name = Param(4) },
            7045 => Event(ServiceEventKind.Installed, record.Data.GetValueOrDefault("ServiceName", ""), record.Data.GetValueOrDefault("ImagePath", "")) with { Name = "" },
            _ => null
        };
    }

    /// <summary>
    /// Windows adds the name that identifies the service to many of its events in binary form, and
    /// when the service got to another state the number of that: "Spooler/4" says that it runs.
    /// Unlike the words in the event, that is the same in every language of Windows.
    /// </summary>
    private static (string Name, ServiceState State) NameIn(string binary)
    {
        if (binary.Length == 0 || binary.Length % 4 != 0 || !binary.All(char.IsAsciiHexDigit)) return ("", ServiceState.Unknown);

        string text = System.Text.Encoding.Unicode.GetString(Convert.FromHexString(binary)).TrimEnd('\0');
        if (text.Length == 0 || text.Any(char.IsControl)) return ("", ServiceState.Unknown);

        // A service cannot have a slash in its name.
        int slash = text.IndexOf('/');
        if (slash < 0) return (text, ServiceState.Unknown);
        return (text[..slash], int.TryParse(text.AsSpan(slash + 1), out int state) && Enum.IsDefined((ServiceState)state) ? (ServiceState)state : ServiceState.Unknown);
    }

    private static bool Is(string one, string other) => one.Equals(other, StringComparison.OrdinalIgnoreCase);
}
