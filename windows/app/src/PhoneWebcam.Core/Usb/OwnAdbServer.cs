using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.Threading;

namespace PhoneWebcam.Core.Usb;

/// <summary>An adb server that runs from the folder of this app. Any other one belongs to somebody else, so it is never ended.</summary>
internal static class OwnAdbServer
{
    private const uint EndPatience = 3000;
    private const int LongestPath = 32768;

    /// <summary>Ends the server, because its files cannot be removed while it runs. Only for the removal of the app.</summary>
    public static void End(string dataFolder)
    {
        if (RealPath(dataFolder) is not { } folder)
        {
            return;
        }

        var ownProgram = Path.Combine(folder, AdbProgram.FolderName, AdbProgram.FileName);
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(AdbProgram.FileName)))
        {
            using (process)
            {
                EndIfItRuns(ownProgram, (uint)process.Id);
            }
        }
    }

    /// <summary>Looks and ends through one handle, so that a process ID that Windows gives away again can never hit another program.</summary>
    private static void EndIfItRuns(string ownProgram, uint processId)
    {
        using var process = PInvoke.OpenProcess_SafeHandle(
            PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_ACCESS_RIGHTS.PROCESS_TERMINATE | PROCESS_ACCESS_RIGHTS.PROCESS_SYNCHRONIZE,
            false,
            processId);
        if (process.IsInvalid)
        {
            return;
        }

        var name = new char[LongestPath];
        var length = (uint)name.Length;
        if (PInvoke.QueryFullProcessImageName(process, PROCESS_NAME_FORMAT.PROCESS_NAME_WIN32, name, ref length)
            && RealPath(new string(name, 0, (int)length)) is { } program
            && program.Equals(ownProgram, StringComparison.OrdinalIgnoreCase)
            && PInvoke.TerminateProcess(process, 1))
        {
            PInvoke.WaitForSingleObject(process, EndPatience);
        }
    }

    /// <summary>Follows all links and short names, so that two paths to the same file are equal, and only those.</summary>
    /// <returns>Null if there is no such file or folder, or if it cannot be opened.</returns>
    private static string? RealPath(string path)
    {
        using var file = PInvoke.CreateFile(
            path,
            0,
            FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE,
            null,
            FILE_CREATION_DISPOSITION.OPEN_EXISTING,
            FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS,
            null);
        if (file.IsInvalid)
        {
            return null;
        }

        var name = new char[LongestPath];
        var length = PInvoke.GetFinalPathNameByHandle(file, name, GETFINALPATHNAMEBYHANDLE_FLAGS.FILE_NAME_NORMALIZED);
        return length > 0 && length < name.Length ? new string(name, 0, (int)length) : null;
    }
}
