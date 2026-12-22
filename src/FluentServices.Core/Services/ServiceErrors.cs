using System.ComponentModel;

namespace FluentServices.Services;

/// <summary>The error numbers of Windows that this app tells apart. Every other one is shown with the words Windows has for it.</summary>
public static class ServiceErrors
{
    public const int AccessDenied = 5;

    /// <summary>"A device attached to the system is not functioning": Windows' word for an error without a better number.</summary>
    public const int Unspecified = 31;

    /// <summary>Other running services depend on the one that is to be stopped.</summary>
    public const int NeededByOthers = 1051;

    /// <summary>The service did not get to the state it was asked for in time.</summary>
    public const int TimedOut = 1053;

    public const int AlreadyRunning = 1056;
    public const int Disabled = 1058;
    public const int NotFound = 1060;

    /// <summary>The service cannot take a request in the state it is in.</summary>
    public const int Busy = 1061;

    /// <summary>
    /// The service is not running. From a start it means that the service did start, and ended again
    /// at once without naming an error.
    /// </summary>
    public const int NotRunning = 1062;

    /// <summary>The service failed with an error number of its own.</summary>
    public const int OwnError = 1066;

    /// <summary>A service that this one needs could not be started.</summary>
    public const int DependencyFailed = 1068;

    /// <summary>The account of the service could not be logged on, for a changed password as a rule.</summary>
    public const int LogonFailed = 1069;

    /// <summary>Nothing has tried to start the service since Windows started.</summary>
    public const int NeverStarted = 1077;

    /// <summary>The user said no when Windows asked for administrator rights.</summary>
    public const int Cancelled = 1223;

    /// <summary>What Windows calls the error, in its own language.</summary>
    public static string TextOf(int code) => new Win32Exception(code).Message;
}

/// <summary>Windows refused something about a service, or a service did not do what it was asked to.</summary>
public sealed class ServiceException : Exception
{
    /// <param name="service">Name of the service; empty when the error is about all of them.</param>
    /// <param name="code">The error number, see <see cref="ServiceErrors"/>.</param>
    public ServiceException(string service, int code) : base(ServiceErrors.TextOf(code))
    {
        Service = service;
        Code = code;
    }

    public string Service { get; }
    public int Code { get; }
}
