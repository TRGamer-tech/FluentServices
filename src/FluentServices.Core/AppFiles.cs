using System.IO.Enumeration;
using FluentServices.Settings;

namespace FluentServices;

/// <summary>
/// The files the app keeps in its data folder, told by their names. That folder is not always the
/// app's alone: the environment variable can name any folder. So what is done to the app's files as
/// a whole is done to these, and to nothing else in the folder.
/// </summary>
internal static class AppFiles
{
    // A star stands for any text. A new kind of file in the data folder belongs on this list.
    private static readonly string[] Names =
    [
        "settings.json", "settings.unreadable.json",
        StartWithWindowsNote.FileName,
        // The logs with their numbered parts.
        "App_Log*.txt", "Error_Log*.txt", "Crash_Log*.txt",
        // What a save that was interrupted left behind.
        "settings.json.tmp"
    ];

    /// <summary>
    /// The app's own among the files directly in <paramref name="folder"/>, as a list that is
    /// complete before the caller deletes the first of them.
    /// </summary>
    public static List<string> In(string folder) =>
        [.. Directory.EnumerateFiles(folder).Where(path => Names.Any(name => Is(name, Path.GetFileName(path))))];

    /// <summary>Deletes a file, also a read-only one, which Windows does not delete as it is.</summary>
    public static void Delete(string file)
    {
        if (!File.Exists(file)) return;

        File.SetAttributes(file, FileAttributes.Normal);
        File.Delete(file);
    }

    /// <summary>For a folder that the app's files have left: it is not left behind empty.</summary>
    public static void RemoveFolderIfEmpty(string folder)
    {
        try
        {
            if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // In use, gone already or no longer empty: then it stays, and an empty folder is in nobody's way.
        }
    }

    private static bool Is(string pattern, string name) => FileSystemName.MatchesSimpleExpression(pattern, name, ignoreCase: true);
}
