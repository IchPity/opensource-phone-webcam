using PhoneWebcam.Core.Session;

namespace PhoneWebcam.Simulator;

/// <summary>
/// A data folder for one run that takes its files and its key in the user profile with it.
/// A run that was killed cannot do that, so the next one cleans up after it.
/// </summary>
internal sealed class TemporaryFolder : IDisposable
{
    private const string Prefix = "PhoneWebcam-temporary-";
    private const string LockName = "in-use";

    private readonly FileStream _lock;

    public TemporaryFolder()
    {
        using var turn = new Turn();
        RemoveLeftovers();
        Path = Directory.CreateTempSubdirectory(Prefix).FullName;
        _lock = new FileStream(File(LockName), FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        using var turn = new Turn();
        _lock.Dispose();
        Remove(Path);
    }

    private static void RemoveLeftovers()
    {
        foreach (var folder in Directory.EnumerateDirectories(System.IO.Path.GetTempPath(), Prefix + "*"))
        {
            try
            {
                // Only works if the run that created the folder is over.
                using var unused = new FileStream(System.IO.Path.Combine(folder, LockName), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            }
            catch (IOException)
            {
                continue;
            }

            Remove(folder);
        }
    }

    private static void Remove(string folder)
    {
        DeviceIdentity.Delete(folder);
        Directory.Delete(folder, recursive: true);
    }

    /// <summary>Several runs can start and end at the same time, but only one of them cleans up at a time.</summary>
    private sealed class Turn : IDisposable
    {
        private readonly Mutex _mutex = new(false, Prefix + "cleanup");

        public Turn()
        {
            try
            {
                _mutex.WaitOne();
            }
            catch (AbandonedMutexException)
            {
                // Somebody was killed while it was their turn. Now it is ours.
            }
        }

        public void Dispose()
        {
            _mutex.ReleaseMutex();
            _mutex.Dispose();
        }
    }
}
