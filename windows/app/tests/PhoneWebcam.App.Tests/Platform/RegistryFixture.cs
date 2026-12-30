using Microsoft.Win32;

namespace PhoneWebcam.App.Tests.Platform;

/// <summary>A branch of the registry that only this test uses and that is gone afterwards.</summary>
public abstract class RegistryFixture : IDisposable
{
    private readonly string _path = $@"Software\OpenSourcePhoneWebcam.Tests-{Guid.NewGuid():N}";

    protected RegistryFixture() => User = Registry.CurrentUser.CreateSubKey(_path);

    protected RegistryKey User { get; }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            User.Dispose();
            Registry.CurrentUser.DeleteSubKeyTree(_path);
        }
    }
}
