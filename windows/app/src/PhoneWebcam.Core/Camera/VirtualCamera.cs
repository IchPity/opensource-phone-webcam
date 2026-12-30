using Microsoft.Win32;
using PhoneWebcam.Core.Client;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Core.Video;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.MediaFoundation;

namespace PhoneWebcam.Core.Camera;

/// <summary>
/// Shows the camera to all programs of the user while the app runs. The camera itself is a DLL that the installer
/// registers. Windows loads it into a service of its own, where it fetches the pictures from the
/// <see cref="FramePipeServer"/>.
/// </summary>
/// <param name="classId">Under which the DLL is registered, with braces.</param>
/// <param name="changed">Called when <see cref="Status"/> has changed.</param>
internal sealed class VirtualCamera(string classId, Log log, Action changed)
{
    private const string Name = "OpenSource Phone Webcam";
    private const int FirstBuildOfWindows11 = 22000;

    private static readonly TimeSpan RetryPause = TimeSpan.FromSeconds(10);

    /// <summary>Between two looks at the privacy settings, while the user is probably about to change them.</summary>
    private static readonly TimeSpan PrivacyPause = TimeSpan.FromSeconds(1);

    /// <summary>When the app ends, Windows removes the camera in any case.</summary>
    private static readonly TimeSpan StopPatience = TimeSpan.FromSeconds(2);

    private readonly CancellationTokenSource _stopping = new();
    private volatile VirtualCameraStatus _status = new(VirtualCameraState.Stopped);
    private MediaFoundation? _mediaFoundation;
    private unsafe IMFVirtualCamera* _camera;
    private Task _running = Task.CompletedTask;

    /// <summary>Knows nothing about the viewers, because they only show up at the frame pipe.</summary>
    public VirtualCameraStatus Status => _status;

    public void Start() => _running = Task.Run(RunAsync);

    public async Task StopAsync()
    {
        await _stopping.CancelAsync().ConfigureAwait(false);
        await _running.WaitAsync(StopPatience).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    /// <summary>Tries until the camera exists, and keeps it until the end.</summary>
    private async Task RunAsync()
    {
        var stop = Task.Delay(Timeout.InfiniteTimeSpan, _stopping.Token);
        while (!_stopping.IsCancellationRequested)
        {
            var status = Create();
            Report(status);
            if (status.State is VirtualCameraState.Running or VirtualCameraState.Unsupported)
            {
                await stop.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
            else if (status.State == VirtualCameraState.NotAllowed)
            {
                while (!CameraPrivacy.IsAllowed && !_stopping.IsCancellationRequested)
                {
                    await Signal.WaitAsync(stop, PrivacyPause).ConfigureAwait(false);
                }
            }
            else
            {
                await Signal.WaitAsync(stop, RetryPause).ConfigureAwait(false);
            }
        }

        Remove();
    }

    private VirtualCameraStatus Create()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, FirstBuildOfWindows11))
        {
            return new VirtualCameraStatus(VirtualCameraState.Unsupported);
        }

        try
        {
            // Without the DLL, Windows would create a camera that shows nothing.
            if (!IsInstalled())
            {
                return new VirtualCameraStatus(VirtualCameraState.NotInstalled);
            }

            _mediaFoundation ??= new MediaFoundation();
            StartCamera();
            return new VirtualCameraStatus(VirtualCameraState.Running);
        }
        catch (Exception exception)
        {
            // Depending on the error code, this can be nearly any type.
            return exception.HResult == HRESULT.E_ACCESSDENIED && !CameraPrivacy.IsAllowed
                ? new VirtualCameraStatus(VirtualCameraState.NotAllowed)
                : new VirtualCameraStatus(VirtualCameraState.Failed, Detail: Log.Describe(exception));
        }
    }

    private bool IsInstalled()
    {
        using var server = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Classes\CLSID\{classId}\InprocServer32");
        return File.Exists(server?.GetValue(null) as string);
    }

    private unsafe void StartCamera()
    {
        IMFVirtualCamera* camera = null;
        try
        {
            fixed (char* name = Name, id = classId)
            {
                PInvoke.MFCreateVirtualCamera(
                    MFVirtualCameraType.MFVirtualCameraType_SoftwareCameraSource,
                    MFVirtualCameraLifetime.MFVirtualCameraLifetime_Session,
                    MFVirtualCameraAccess.MFVirtualCameraAccess_CurrentUser,
                    name,
                    id,
                    null,
                    0,
                    &camera).ThrowOnFailure();
            }

            camera->Start(null);
            _camera = camera;
            camera = null;
        }
        finally
        {
            MediaFoundation.Release(ref camera);
        }
    }

    private unsafe void Remove()
    {
        if (_camera is not null)
        {
            try
            {
                // Without a Shutdown before. Remove shuts down as well, and twice would keep Windows from removing the camera.
                _camera->Remove();
            }
            catch (Exception exception)
            {
                log.Warning("Cannot remove the virtual camera", exception);
            }

            MediaFoundation.Release(ref _camera);
        }

        _mediaFoundation?.Dispose();
    }

    private void Report(VirtualCameraStatus status)
    {
        if (_status != status)
        {
            log.Info($"Virtual camera: {status.State}{(status.Detail is null ? "" : $", {status.Detail}")}");
            _status = status;
            changed();
        }
    }
}
