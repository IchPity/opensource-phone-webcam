using PhoneWebcam.Core.Camera;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Camera;

/// <summary>
/// The real camera needs a DLL that only an administrator can register, so it is tested by the workflow for Windows
/// with the simulator. This is what works everywhere.
/// </summary>
public sealed class VirtualCameraTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task Without_the_dll_the_camera_is_not_installed()
    {
        var changed = new TaskCompletionSource();
        var camera = new VirtualCamera(Guid.NewGuid().ToString("B"), new Log(_folder.Path), changed.SetResult);
        Assert.Equal(new VirtualCameraStatus(VirtualCameraState.Stopped), camera.Status);

        camera.Start();

        await changed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Assert.Equal(new VirtualCameraStatus(VirtualCameraState.NotInstalled), camera.Status);
        await camera.StopAsync();
    }
}
