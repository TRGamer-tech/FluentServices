namespace FluentServices.Services;

/// <summary>Which services the list is about. The member names are what the settings file stores.</summary>
public enum ServiceView
{
    All,

    /// <summary>The ones the user pinned.</summary>
    Pinned,

    /// <summary>The ones that start with Windows and are stopped all the same, see <see cref="ServiceInfo.ShouldBeRunning"/>.</summary>
    NotRunning,

    /// <summary>The ones that did not come with Windows or another Microsoft product.</summary>
    NotMicrosoft
}
