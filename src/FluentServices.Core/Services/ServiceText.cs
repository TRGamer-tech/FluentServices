using System.Globalization;
using FluentServices.Localization;

namespace FluentServices.Services;

/// <summary>Puts into words what services are, do and fail with.</summary>
public static class ServiceText
{
    public static string State(ServiceState state) => Loc.Get("State." + state);

    public static string Startup(StartupType startup) => Loc.Get("Startup." + startup);

    /// <summary>The startup type and whether triggers start the service as well, e.g. "Manual (trigger start)".</summary>
    public static string Startup(ServiceConfiguration configuration) =>
        configuration.HasTriggers
            ? Loc.Format("Text.DetailFormat", Startup(configuration.Startup), Loc.Get("Services.TriggerStart"))
            : Startup(configuration.Startup);

    /// <summary>The account a service runs as. The three that Windows has for its own services go by the names its console shows.</summary>
    public static string Account(ServiceInfo service)
    {
        string account = service.Configuration.Account;
        if (service.Status.IsPerUser) return Loc.Get("Account.SignedInUser");
        return account.ToUpperInvariant() switch
        {
            // Windows leaves it out for a service that was set up without one, and then uses this.
            "" => service.Configuration.IsReadable ? Loc.Get("Account.LocalSystem") : "",
            "LOCALSYSTEM" or @"NT AUTHORITY\SYSTEM" => Loc.Get("Account.LocalSystem"),
            @"NT AUTHORITY\LOCALSERVICE" or @"NT AUTHORITY\LOCAL SERVICE" => Loc.Get("Account.LocalService"),
            @"NT AUTHORITY\NETWORKSERVICE" or @"NT AUTHORITY\NETWORK SERVICE" => Loc.Get("Account.NetworkService"),
            _ => account
        };
    }

    /// <summary>The error a stopped service ended with, in words; empty when it ended well or has not run since Windows started.</summary>
    public static string LastError(ServiceStatus status) => status.State != ServiceState.Stopped
        ? ""
        : status.ExitCode switch
        {
            0 or NeverStarted => "",
            ServiceErrors.OwnError => Loc.Format("Services.OwnErrorFormat", Number(status.OwnExitCode)),
            var code => $"{ServiceErrors.TextOf(code)} ({Number(code)})"
        };

    private const int NeverStarted = 1077;

    /// <summary>Why a command failed for a service, as a sentence that names it.</summary>
    /// <param name="service">The name people know it by.</param>
    /// <param name="status">What the service is doing now, if it still exists.</param>
    /// <param name="isElevated">Whether the command was carried out with administrator rights.</param>
    public static string Failure(string service, ServiceVerb verb, int code, ServiceStatus? status, bool isElevated)
    {
        string? known = code switch
        {
            ServiceErrors.AccessDenied => isElevated ? "Services.Error.Protected" : "Services.Error.Denied",
            ServiceErrors.NotFound => "Services.Error.Gone",
            ServiceErrors.TimedOut => "Services.Error.TimedOut",
            ServiceErrors.Disabled => "Services.Error.Disabled",
            ServiceErrors.DependencyFailed => "Services.Error.DependencyFailed",
            ServiceErrors.LogonFailed => "Services.Error.LogonFailed",
            ServiceErrors.Busy => "Services.Error.Busy",
            ServiceErrors.NotRunning when verb is ServiceVerb.Start or ServiceVerb.Restart or ServiceVerb.Resume => "Services.Error.EndedAgain",
            ServiceErrors.Unspecified => "Services.Error.Unspecified",
            _ => null
        };
        if (known is not null) return Loc.Format(known, service);

        string reason = code == ServiceErrors.OwnError
            ? Loc.Format("Services.OwnErrorFormat", Number(status?.OwnExitCode ?? 0))
            : $"{ServiceErrors.TextOf(code)} ({Number(code)})";
        return Loc.Format("Services.Error.OtherFormat", service, reason);
    }

    // The way they are searched for: errors of Windows as plain numbers, the longer ones of COM and the like in hexadecimal.
    private static string Number(int code) =>
        code is >= 0 and <= 0xFFFF ? code.ToString(CultureInfo.InvariantCulture) : "0x" + code.ToString("X8", CultureInfo.InvariantCulture);
}
