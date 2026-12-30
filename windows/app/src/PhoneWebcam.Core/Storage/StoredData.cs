using System.Security.Cryptography;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Usb;

namespace PhoneWebcam.Core.Storage;

/// <summary>Everything this library keeps on the PC.</summary>
internal static class StoredData
{
    /// <summary>A virus scanner may hold a file for a moment.</summary>
    private static readonly TimeSpan FilePatience = TimeSpan.FromMilliseconds(500);

    private static readonly string[] Files =
    [
        DeviceIdentity.FileName,
        SettingsStore.FileName,
        SettingsStore.FileName + JsonFile<SettingsFile>.BackupSuffix,
        SettingsStore.FileName + JsonFile<SettingsFile>.NewSuffix,
        Log.FileName,
        Log.OldFileName,
    ];

    /// <summary>
    /// Removes as much as possible, one by one, so that nothing keeps the rest. Goes by name and never through a link,
    /// because whatever else is in the folder does not come from here.
    /// </summary>
    public static void Remove(string folder)
    {
        Try(() => DeviceIdentity.DeleteKey(folder));
        Try(() => OwnAdbServer.End(folder));
        foreach (var name in new[] { AdbProgram.FolderName, AdbProgram.NewFolderName })
        {
            Remove(Path.Combine(folder, name), AdbProgram.Files);
        }

        Remove(folder, Files);
    }

    private static void Remove(string folder, IEnumerable<string> files)
    {
        if (!Directory.Exists(folder) || File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))
        {
            return;
        }

        foreach (var file in files)
        {
            Try(() => File.Delete(Path.Combine(folder, file)));
        }

        Try(() =>
        {
            if (!Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        });
    }

    private static void Try(Action action)
    {
        try
        {
            Patience.Try(FilePatience, () =>
            {
                action();
                return true;
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
        {
            // It stays. The app is being removed, so nobody is there to be told.
        }
    }
}
