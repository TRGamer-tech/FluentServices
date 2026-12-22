namespace FluentServices.TestService;

/// <summary>
/// What the service of the tests can be told to do beyond running until it is stopped: as
/// arguments of its program, for good, or as arguments of one start.
/// </summary>
public static class Does
{
    /// <summary>It can be paused.</summary>
    public const string Pause = "--pause";

    /// <summary>It takes its time to start, and says so.</summary>
    public static string StartSlowly(int seconds) => $"--start-slowly={seconds}";

    /// <summary>It gives up while it is starting, with an error of Windows.</summary>
    public static string FailToStart(int error) => $"--fail-to-start={error}";

    /// <summary>It runs for two seconds and ends properly, but with an error of Windows.</summary>
    public static string EndWithError(int error) => $"--end-with-error={error}";

    /// <summary>It runs for two seconds, and then its process is gone without a word.</summary>
    public const string Crash = "--crash";

    /// <summary>The number after <paramref name="what"/>, or null if the arguments do not have it.</summary>
    internal static int? Number(IEnumerable<string> arguments, string what) =>
        arguments.FirstOrDefault(argument => argument.StartsWith(what, StringComparison.Ordinal)) is { } found ? int.Parse(found[what.Length..]) : null;
}
