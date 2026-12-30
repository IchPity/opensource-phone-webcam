using System.IO;
using System.Security;

namespace PhoneWebcam.App.Platform;

/// <summary>Removes everything the program has stored for this user. The uninstaller calls it, an update never does.</summary>
public static class UserData
{
    /// <summary>The uninstaller waits for the program, so it must never take long.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(8);

    /// <summary>Removes as much as possible. What cannot be removed stays, because nobody is there to answer a question.</summary>
    public static void RemoveAll() =>
        Task.Run(() => Remove(SettingsStore.Folder, Autostart.ForThisProgram)).Wait(Patience);

    internal static void Remove(string folder, Autostart autostart)
    {
        Try(() => autostart.IsOn = false);
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
        {
            return;
        }

        // One by one, so that a file that is still in use does not keep the others.
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        Try(() =>
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*", options))
            {
                Try(() => File.Delete(file));
            }
        });
        Try(() => Directory.Delete(folder, recursive: true));
    }

    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
        }
    }
}
