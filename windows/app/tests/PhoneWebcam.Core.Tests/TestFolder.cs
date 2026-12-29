using PhoneWebcam.Core.Session;

namespace PhoneWebcam.Core.Tests;

/// <summary>A temporary data folder that takes its files and its key with it.</summary>
internal sealed class TestFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("PhoneWebcam-test-").FullName;

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        DeviceIdentity.Delete(Path);
        Directory.Delete(Path, recursive: true);
    }
}
