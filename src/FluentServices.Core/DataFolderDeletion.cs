namespace FluentServices;

/// <summary>
/// Deletes the files the app keeps for the user, which is what "Delete App Data" in the settings
/// asks for. Uninstalling never does this: the files are outside the installer's folder so that
/// they outlive an update or a reinstallation.
/// </summary>
/// <remarks>
/// Only the app's own files go. Whatever else the folder holds stays: it may be one that somebody
/// chose, and next to it may be the folders of the publisher's other apps. A file that cannot be
/// deleted stays as well, without a word: this runs as the last thing a process does, when the log
/// is closed and no window is left to say so.
/// </remarks>
public static class DataFolderDeletion
{
    public static void Run(AppPaths paths)
    {
        DeleteAppFiles(paths.DataFolder);
        if (paths.PublisherFolder is { } publisherFolder) AppFiles.RemoveFolderIfEmpty(publisherFolder);
    }

    private static void DeleteAppFiles(string folder)
    {
        if (!Directory.Exists(folder)) return;

        try
        {
            foreach (string file in AppFiles.In(folder)) Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The folder cannot be listed, so there is nothing to tell the app's files by.
            return;
        }

        AppFiles.RemoveFolderIfEmpty(folder);
    }

    private static void Delete(string file)
    {
        try
        {
            AppFiles.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // In use by another program, or not the user's to delete.
        }
    }
}
