using PhoneWebcam.Core;
using PhoneWebcam.Core.Client;

namespace PhoneWebcam.Simulator;

/// <summary>
/// Plays the PC as well: the client of the Windows program without its window. Everything behind the phone is real,
/// so other programs can use the virtual camera if its DLL is registered.
/// </summary>
/// <param name="folder">Where the client keeps its data.</param>
/// <param name="write">Gets one line of English for each change.</param>
internal sealed class PcSide : IAsyncDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SummaryInterval = TimeSpan.FromSeconds(5);

    private readonly WebcamClient _client;
    private readonly Action<string> _write;
    private readonly bool _hasCable;
    private string? _connection;
    private string? _camera;
    private long _lastSummary;

    /// <param name="adbPort">Where the simulator plays the adb server. Without a cable, this must not touch real phones of this PC.</param>
    public PcSide(string folder, int? adbPort, Action<string> write)
    {
        _write = write;
        _hasCable = adbPort is not null;
        _client = new WebcamClient(new ClientSetup { DataFolder = folder, AdbPort = adbPort ?? 0, AdbFolders = [] });
        _client.StateChanged += OnStateChanged;
    }

    /// <summary>Pairs with the phone and waits for the first picture and the virtual camera.</summary>
    /// <returns>False if no picture arrives.</returns>
    public async Task<bool> StartAsync(int phonePort, CancellationToken cancellationToken)
    {
        await _client.StartAsync();
        if (_hasCable)
        {
            while (!_client.State.Phones.Any(phone => phone.Routes is [{ State: RouteState.Ready }, ..]))
            {
                await Task.Delay(50, cancellationToken);
            }

            _client.Connect(_client.State.Phones[0].Id);
        }
        else
        {
            _client.ConnectToAddress($"127.0.0.1:{phonePort}");
        }

        if (!await ShowsPicturesAsync(cancellationToken))
        {
            return false;
        }

        while (_client.State.VirtualCamera.State == VirtualCameraState.Stopped)
        {
            await Task.Delay(50, cancellationToken);
        }

        return true;
    }

    /// <summary>Looks at the preview until a new picture is there. In between, only the virtual camera asks for pictures.</summary>
    public async Task<bool> ShowsPicturesAsync(CancellationToken cancellationToken)
    {
        var hasPicture = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _client.PictureReady += OnPicture;
        _client.SetPreviewVisible(true);
        try
        {
            await hasPicture.Task.WaitAsync(Patience, cancellationToken);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            _client.SetPreviewVisible(false);
            _client.PictureReady -= OnPicture;
        }

        void OnPicture(in Picture picture) => hasPicture.TrySetResult();
    }

    public ValueTask DisposeAsync() => _client.DisposeAsync();

    private void OnStateChanged(ClientState state)
    {
        if (state.Pairing is { } prompt)
        {
            _client.AnswerPairing(prompt, codesMatch: true);
        }

        var problem = state.Connection.Problem is { } reason ? $", {reason}" : "";
        WriteChange(ref _connection, $"PC: {state.Connection.Phase}{problem}");
        var (cameraState, viewers, detail) = state.VirtualCamera;
        WriteChange(ref _camera, $"Virtual camera: {cameraState}{(detail is null ? "" : $", {detail}")}, used by {viewers}");

        if (state.Statistics is { } numbers && Environment.TickCount64 - _lastSummary >= SummaryInterval.TotalMilliseconds)
        {
            _lastSummary = Environment.TickCount64;
            _write($"PC: {numbers.Width} x {numbers.Height}, {numbers.FramesPerSecond:0.0} fps, {numbers.KilobitsPerSecond:0} kbit/s, "
                   + $"{numbers.LatencyMs:0.0} ms from capture to decoded picture, {numbers.LostFrames} lost");
        }
    }

    private void WriteChange(ref string? last, string text)
    {
        if (text != last)
        {
            last = text;
            _write(text);
        }
    }
}
