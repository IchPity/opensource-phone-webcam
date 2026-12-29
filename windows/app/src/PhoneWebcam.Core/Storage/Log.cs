using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace PhoneWebcam.Core.Storage;

/// <summary>
/// A small log file for troubleshooting. Users attach it to public bug reports, so nothing written here may contain
/// names, addresses, serial numbers, keys or codes. Exceptions are logged without their message for the same reason.
/// </summary>
internal sealed class Log(string folder)
{
    public const string FileName = "log.txt";
    public const string OldFileName = "log.old.txt";

    private const long MaxFileSize = 512 * 1024;

    private readonly Lock _gate = new();
    private readonly string _path = Path.Combine(folder, FileName);

    public void Info(string text) => Write("INFO ", text);

    public void Warning(string text, Exception? exception = null) =>
        Write("WARN ", exception is null ? text : $"{text}: {Describe(exception)}");

    /// <summary>For errors that should not happen, with the place where they did.</summary>
    public void Error(string text, Exception exception) =>
        Write("ERROR", $"{text}: {Describe(exception)}{Environment.NewLine}{new StackTrace(exception, fNeedFileInfo: false)}");

    /// <summary>What went wrong, without the message, which may quote an address or a path.</summary>
    public static string Describe(Exception exception)
    {
        var code = exception switch
        {
            SocketException socket => socket.SocketErrorCode.ToString(),
            Win32Exception win32 => $"error {win32.NativeErrorCode}",
            _ => $"0x{exception.HResult:X8}",
        };
        var text = $"{exception.GetType().Name} ({code})";
        return exception.InnerException is { } inner ? $"{text} < {Describe(inner)}" : text;
    }

    private void Write(string level, string text)
    {
        var time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(folder);
                if (new FileInfo(_path) is { Exists: true, Length: > MaxFileSize })
                {
                    File.Move(_path, Path.Combine(folder, OldFileName), overwrite: true);
                }

                File.AppendAllText(_path, $"{time} {level} {text}{Environment.NewLine}", Encoding.UTF8);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A full disk or a locked log file must not stop the camera.
            }
        }
    }
}
