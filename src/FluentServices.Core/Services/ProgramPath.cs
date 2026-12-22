namespace FluentServices.Services;

/// <summary>Takes the program out of the command line of a service.</summary>
public static class ProgramPath
{
    /// <summary>
    /// The full path of the program that Windows starts for <paramref name="commandLine"/>, or the best
    /// guess when there is no such file. Empty for an empty command line.
    /// </summary>
    /// <remarks>
    /// Without quotation marks a path with spaces is ambiguous: "C:\Program Files\App\app.exe -x" could
    /// mean the program C:\Program with arguments. Windows tries what stands before each space, from
    /// left to right, and takes the first program there is. So does this.
    /// </remarks>
    /// <param name="exists">Whether there is a file of that path.</param>
    public static string Of(string commandLine, Func<string, bool> exists)
    {
        string text = commandLine.Trim();
        if (text.Length == 0) return "";

        if (text[0] == '"')
        {
            int end = text.IndexOf('"', 1);
            return Full(end < 0 ? text[1..] : text[1..end]);
        }

        for (int space = text.IndexOf(' '); space >= 0; space = text.IndexOf(' ', space + 1))
        {
            if (Existing(Full(text[..space])) is { } found) return found;
        }
        string whole = Full(text);
        if (Existing(whole) is { } file) return file;

        // Nothing there to go by: what ends in .exe is the program, or else the first word.
        int extension = whole.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return extension >= 0 ? whole[..(extension + 4)] : whole.Split(' ')[0];

        string? Existing(string path) => exists(path) ? path : exists(path + ".exe") ? path + ".exe" : null;
    }

    // Windows also knows paths that Explorer does not: relative to its own folder, or with a prefix of the kernel's.
    private static string Full(string path)
    {
        path = Environment.ExpandEnvironmentVariables(path);
        if (path.StartsWith(@"\??\", StringComparison.Ordinal)) path = path[4..];
        if (path.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) return WindowsFolder + path[@"\SystemRoot".Length..];
        if (path.StartsWith(@"System32\", StringComparison.OrdinalIgnoreCase)) return WindowsFolder + @"\" + path;
        return path;
    }

    private static string WindowsFolder =>
        Environment.GetFolderPath(Environment.SpecialFolder.Windows) is { Length: > 0 } folder ? folder : @"C:\Windows";
}
