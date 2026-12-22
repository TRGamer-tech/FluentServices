namespace FluentServices.Services;

/// <summary>When Windows starts a service. The member names are what the command line and the elevated command use.</summary>
public enum StartupType
{
    /// <summary>Windows did not let the app read it.</summary>
    Unknown,

    /// <summary>With Windows.</summary>
    Automatic,

    /// <summary>With Windows, but only once the services that start right away are up.</summary>
    AutomaticDelayed,

    /// <summary>When a program, another service or the user asks for it.</summary>
    Manual,

    /// <summary>Never.</summary>
    Disabled
}
