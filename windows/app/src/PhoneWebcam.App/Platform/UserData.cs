using System.IO;
using System.Security;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Platform;

/// <summary>Removes everything the program has stored for this user. The uninstaller calls it, an update never does.</summary>
public static class UserData
{
    private static readonly string[] OwnFiles =
        [SettingsStore.FileName, SettingsStore.FileName + SettingsStore.NewSuffix, CrashReport.NamePattern];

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

        // Only by name and one by one: other files do not come from here, and one in use does not keep the rest.
        foreach (var name in OwnFiles)
        {
            Try(() =>
            {
                foreach (var file in Directory.GetFiles(folder, name))
                {
                    Try(() => File.Delete(file));
                }
            });
        }

        // Comes last, because it also removes the folder if nothing is left in it.
        WebcamClient.RemoveUserData(folder);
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
