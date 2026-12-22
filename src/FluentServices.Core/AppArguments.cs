namespace FluentServices;

/// <summary>Switches the app starts itself with. They are not meant for people, so the command line does not list them.</summary>
public static class AppArguments
{
    /// <summary>Given to a restarted instance, so it waits for the one that started it to end.</summary>
    public const string AfterRestart = "--after-restart";

    /// <summary>Followed by a command for services: carries it out as administrator and ends, without opening a window.</summary>
    public const string ElevatedCommand = "--elevated-command";
}
