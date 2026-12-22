namespace FluentServices.SetupHelper;

internal static class Program
{
    /// <summary>When the Setup finds an older version, it runs <c>end &lt;app&gt;</c> before it removes that version.</summary>
    /// <returns>Zero, or the error code of what went wrong: Windows Installer writes it to its log.</returns>
    private static int Main(string[] args)
    {
        try
        {
            return args.Length == 2 && args[0] == "end" && RunningApp.End(args[1], TimeSpan.FromSeconds(15)) ? 0 : 1;
        }
        catch (Exception ex)
        {
            return ex.HResult;
        }
    }
}
