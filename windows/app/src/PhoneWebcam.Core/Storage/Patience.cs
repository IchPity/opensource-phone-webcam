using System.Security.Cryptography;

namespace PhoneWebcam.Core.Storage;

/// <summary>
/// Repeats what can fail for a moment, mostly because a virus scanner or a backup program holds a file open.
/// Taking such a file for lost would cost the user all pairings.
/// </summary>
internal static class Patience
{
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(50);

    /// <exception cref="Exception">The last error, if it did not go away in time.</exception>
    public static T Try<T>(TimeSpan patience, Func<T> action)
    {
        for (var waited = TimeSpan.Zero; ; waited += Pause)
        {
            try
            {
                return action();
            }
            catch (Exception exception) when (waited < patience && CanPass(exception))
            {
                Thread.Sleep(Pause);
            }
        }
    }

    private static bool CanPass(Exception exception) =>
        exception is (IOException and not (FileNotFoundException or DirectoryNotFoundException))
            or UnauthorizedAccessException
            or CryptographicException;
}
