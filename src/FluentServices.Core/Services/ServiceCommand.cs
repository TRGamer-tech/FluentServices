using System.Text.Json;
using System.Text.Json.Serialization;

namespace FluentServices.Services;

public enum ServiceVerb
{
    Start,
    Stop,

    /// <summary>Stop and start again, together with the running services that depend on it.</summary>
    Restart,
    Pause,
    Resume,

    /// <summary>Change the startup type, the recovery settings, or both.</summary>
    Configure
}

/// <summary>Something to do with one or more services. It can be handed as text to a copy of the app that runs as administrator.</summary>
/// <param name="Services">The names of the services, in the order to take them in.</param>
public sealed record ServiceCommand(ServiceVerb Verb, ValueList<string> Services)
{
    /// <summary>For <see cref="ServiceVerb.Configure"/>: the new startup type; null to leave it as it is.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StartupType? Startup { get; init; }

    /// <summary>For <see cref="ServiceVerb.Configure"/>: the new recovery settings; null to leave them as they are.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RecoverySettings? Recovery { get; init; }

    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public string ToText() => JsonSerializer.Serialize(this, Json);

    /// <summary>
    /// Reads what <see cref="ToText"/> wrote. Null for anything else: this is what a process with
    /// administrator rights gets to do, so nothing is guessed.
    /// </summary>
    public static ServiceCommand? Parse(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<ServiceCommand>(text, Json) is { IsComplete: true } command ? command : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private bool IsComplete =>
        Services is { Count: > 0 } && !Services.Any(string.IsNullOrWhiteSpace)
        && (Verb == ServiceVerb.Configure
            ? (Startup is not null || Recovery is not null) && Startup != StartupType.Unknown
            : Startup is null && Recovery is null);
}

/// <summary>A service a command did not succeed with, and why.</summary>
/// <param name="Code">The error number, see <see cref="ServiceErrors"/>.</param>
public sealed record ServiceFailure(string Service, int Code);
