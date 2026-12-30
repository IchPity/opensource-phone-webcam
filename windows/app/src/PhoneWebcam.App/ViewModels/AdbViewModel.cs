using System.IO;
using System.Net.Http;
using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

/// <summary>Offers to download adb. Nothing is downloaded before the user has agreed by pressing the button.</summary>
public sealed class AdbViewModel : Observable
{
    private readonly IWebcamClient _client;
    private readonly UiThread _ui;
    private readonly Texts _texts;
    private CancellationTokenSource? _download;
    private AdbState _state;
    private double _progress;
    private bool _hasFailed;

    public AdbViewModel(IWebcamClient client, UiThread ui, Texts texts)
    {
        (_client, _ui, _texts) = (client, ui, texts);
        Install = new Command(() => _ = InstallAsync());
        Cancel = new Command(() => _download?.Cancel());
    }

    public bool IsNeeded => _state is AdbState.Missing or AdbState.Failed || IsInstalling;

    public string Title => _texts[_state == AdbState.Failed ? "Adb_Failed_Title" : "Adb_Missing_Title"];

    public string Text => _texts[_state == AdbState.Failed ? "Adb_Failed_Text" : "Adb_Missing_Text"];

    public bool IsInstalling => _download is not null;

    /// <summary>From 0 to 1.</summary>
    public double Progress
    {
        get => _progress;
        private set => Set(ref _progress, value);
    }

    public bool HasFailed
    {
        get => _hasFailed;
        private set => Set(ref _hasFailed, value);
    }

    public Command Install { get; }

    public Command Cancel { get; }

    public void Update(ClientState state)
    {
        _state = state.Adb;
        NotifyAll();
    }

    private async Task InstallAsync()
    {
        if (IsInstalling)
        {
            return;
        }

        HasFailed = false;
        Progress = 0;
        using var download = new CancellationTokenSource();
        _download = download;
        NotifyAll();
        try
        {
            await _client.InstallAdbAsync(new ProgressOn(_ui, value => Progress = value), download.Token);
        }
        catch (OperationCanceledException) when (download.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException
            or InvalidDataException or OperationCanceledException)
        {
            HasFailed = true;
        }
        finally
        {
            _download = null;
            NotifyAll();
        }
    }
}
