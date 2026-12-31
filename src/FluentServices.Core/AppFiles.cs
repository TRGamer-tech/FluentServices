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

    /// <summary>
    /// Reads a file while leaving it free for everything: a second process that looks at a file
    /// must not make its owner's replacing of that file fail.
    /// </summary>
    public static string ReadText(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Writes a file in one step: whoever reads it finds either all of what was there before or all
    /// of the new content, also after a power cut.
    /// </summary>
    public static void Write(string file, ReadOnlySpan<byte> content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp = file + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(content);
            // On the disk before it takes the place of the old file: after a power cut the file is
            // either the old or the new one, not an empty one.
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, file, overwrite: true);
    }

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
