using System.Globalization;
using FluentServices.Localization;
using FluentServices.Services;

namespace FluentServices.History;

/// <summary>Puts the events of services into words.</summary>
public static class HistoryText
{
    /// <summary>What happened, in a few words, e.g. "Stopped unexpectedly".</summary>
    public static string Label(ServiceEvent e) => Loc.Get("Event." + e.Kind);

    /// <summary>What the event says beyond its label: the error, for one. Empty when there is nothing more to say.</summary>
    public static string Detail(ServiceEvent e) => e.Kind switch
    {
        ServiceEventKind.CouldNotStart when Value(e, 1) is { Length: > 0 } needed =>
            Sentence(Loc.Format("Event.Detail.NeedsFormat", needed), Error(Value(e, 0))),
        ServiceEventKind.CouldNotLogOn => Sentence(Loc.Format("Event.Detail.AccountFormat", Value(e, 1)), Error(Value(e, 0))),
        ServiceEventKind.RecoveryFailed => Sentence(Value(e, 1), Error(Value(e, 0))),
        ServiceEventKind.CouldNotStart or ServiceEventKind.EndedWithError => Error(Value(e, 0)),
        ServiceEventKind.Crashed => Sentence(Loc.Format("Event.Detail.CrashFormat", Value(e, 0)), Value(e, 1)),
        ServiceEventKind.DidNotAnswer => int.TryParse(Value(e, 0), NumberStyles.None, CultureInfo.InvariantCulture, out int milliseconds)
            ? Loc.Format("Event.Detail.WaitedFormat", (milliseconds / 1000.0).ToString("0.#", CultureInfo.CurrentCulture))
            : "",
        ServiceEventKind.StartupChanged => Loc.Format("Event.Detail.ChangedFormat", Startup(Value(e, 0)), Startup(Value(e, 1))),
        _ => Value(e, 0)
    };

    /// <summary>The events of one service as a CSV file, in the order given. Times are ISO 8601 with their offset from UTC.</summary>
    /// <param name="service">The name that identifies the service. The events themselves have now this name of it and now the other.</param>
    public static byte[] ToCsv(IEnumerable<ServiceEvent> events, string service, TimeZoneInfo zone) => Csv.Write(
        ["Time", "EventId", "Service", "Event", "Details"],
        events.Select(e => new[]
        {
            TimeZoneInfo.ConvertTime(e.Time, zone).ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture),
            e.EventId.ToString(CultureInfo.InvariantCulture),
            service,
            Label(e),
            Detail(e)
        }));

    /// <summary>
    /// The events name a startup type in the language of Windows. English is the one whose words for
    /// it, "demand start" for one, nobody uses otherwise; the other languages say what people know.
    /// </summary>
    private static string Startup(string value) => value switch
    {
        "auto start" => ServiceText.Startup(StartupType.Automatic),
        "demand start" => ServiceText.Startup(StartupType.Manual),
        "disabled" => ServiceText.Startup(StartupType.Disabled),
        _ => value
    };

    private static string Value(ServiceEvent e, int index) => index < e.Values.Count ? e.Values[index] : "";

    /// <summary>The events name an error by its number, as "%%1053". Windows' own viewer looks up the words for it as well.</summary>
    private static string Error(string value) =>
        value.StartsWith("%%", StringComparison.Ordinal) && long.TryParse(value.AsSpan(2), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number)
            ? ServiceErrors.TextOf(unchecked((int)number))
            : value;

    private static string Sentence(string first, string second) =>
        first.Length == 0 ? second : second.Length == 0 ? first : first + " " + second;
}
