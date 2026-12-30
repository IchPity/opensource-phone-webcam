using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using PhoneWebcam.Core.Client;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Core.Video;
using Windows.Win32;
using Windows.Win32.Security;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.Pipes;

namespace PhoneWebcam.Core.Camera;

/// <summary>
/// Gives the newest picture to the virtual camera, which runs inside a service of Windows. See protocol/FRAME-PIPE.md.
/// </summary>
/// <param name="name">Name of the pipe without the prefix that all pipes have.</param>
/// <param name="changed">Called when a program begins or ends to use the camera.</param>
internal sealed class FramePipeServer(string name, PictureHub pictures, Log log, Action changed)
{
    private const int MaxClients = 16;

    // Enough for the header. The picture goes straight from our memory to that of the camera.
    private const int BufferSize = 4096;

    private static readonly TimeSpan RetryPause = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ViewerLifetime = TimeSpan.FromSeconds(3);

    /// <summary>The camera asks at least once per second, and reads its answer at once. Whoever does not is stuck.</summary>
    private static readonly TimeSpan LongestSilence = TimeSpan.FromSeconds(10);

    private readonly CancellationTokenSource _stopping = new();
    private readonly Lock _gate = new();
    private readonly List<Client> _clients = [];
    private readonly byte[] _access = DescribeAccess();
    private Task _listening = Task.CompletedTask;
    private bool _hasWarned;

    /// <summary>How many programs use the camera right now.</summary>
    public int Viewers
    {
        get
        {
            lock (_gate)
            {
                return _clients.Count(client => client.IsViewer);
            }
        }
    }

    /// <summary>Why the camera cannot get any pictures. Null if everything is fine.</summary>
    public string? Problem { get; private set; }

    public void Start() => _listening = Task.Run(ListenAsync);

    public async Task StopAsync()
    {
        await _stopping.CancelAsync().ConfigureAwait(false);
        await _listening.ConfigureAwait(false);
        Task[] talks;
        lock (_gate)
        {
            talks = [.. _clients.Select(client => client.Talk)];
        }

        await Task.WhenAll(talks).ConfigureAwait(false);
    }

    private async Task ListenAsync()
    {
        while (!_stopping.IsCancellationRequested)
        {
            try
            {
                await AcceptAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                // Most likely another program of this user holds the name, for example this app in the moment it ends.
                if (Problem is null)
                {
                    log.Warning("Cannot open the frame pipe", exception);
                }

                SetProblem($"Frame pipe: {Log.Describe(exception)}");
                await Task.Delay(RetryPause, _stopping.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task AcceptAsync()
    {
        // From here on there always is an instance of ours, so nobody else can get hold of the name.
        var pipe = Open(isFirst: true);
        try
        {
            SetProblem(null);
            while (true)
            {
                var isConnected = await WaitForClientAsync(pipe).ConfigureAwait(false);
                var next = Open(isFirst: false);
                if (!isConnected || !TryServe(pipe))
                {
                    await pipe.DisposeAsync().ConfigureAwait(false);
                }

                pipe = next;
            }
        }
        finally
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <returns>False if the client has already left again.</returns>
    private async Task<bool> WaitForClientAsync(NamedPipeServerStream pipe)
    {
        try
        {
            await pipe.WaitForConnectionAsync(_stopping.Token).ConfigureAwait(false);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <returns>False if there are too many clients.</returns>
    private bool TryServe(NamedPipeServerStream pipe)
    {
        lock (_gate)
        {
            if (_clients.Count == MaxClients)
            {
                return false;
            }

            var client = new Client();
            _clients.Add(client);
            client.Talk = Task.Run(() => TalkAsync(pipe, client));
            return true;
        }
    }

    private async Task TalkAsync(NamedPipeServerStream pipe, Client client)
    {
        try
        {
            await using (pipe)
            {
                var message = new byte[FramePipe.ResponseSize];
                while (await ReadAsync(pipe, message).ConfigureAwait(false) is { } request)
                {
                    if (client.Note(request.IsInUse))
                    {
                        changed();
                    }

                    await AnswerAsync(pipe, client, request, message).ConfigureAwait(false);
                }
            }

            if (!Interlocked.Exchange(ref _hasWarned, true))
            {
                log.Warning("A client of the frame pipe breaks the rules");
            }
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
            // The camera was closed, is stuck, or the app ends.
        }
        catch (Exception exception)
        {
            log.Error("The frame pipe failed", exception);
        }
        finally
        {
            lock (_gate)
            {
                _clients.Remove(client);
            }

            changed();
        }
    }

    private async Task<FrameRequest?> ReadAsync(NamedPipeServerStream pipe, byte[] message)
    {
        using var patience = CreatePatience();
        var request = message.AsMemory(0, FramePipe.RequestSize);
        await pipe.ReadExactlyAsync(request, patience.Token).ConfigureAwait(false);
        return FramePipe.ReadRequest(request.Span);
    }

    private async Task AnswerAsync(NamedPipeServerStream pipe, Client client, FrameRequest request, byte[] message)
    {
        var (picture, sequence) = await WaitForPictureAsync(client, request).ConfigureAwait(false);
        try
        {
            using var patience = CreatePatience();
            client.HasPicture = picture is not null;
            if (picture is null)
            {
                FramePipe.WriteNoPicture(message);
                await pipe.WriteAsync(message, patience.Token).ConfigureAwait(false);
            }
            else if (sequence == request.LastSequence)
            {
                FramePipe.WriteNoNewFrame(message);
                await pipe.WriteAsync(message, patience.Token).ConfigureAwait(false);
            }
            else
            {
                FramePipe.WriteFrame(message, Describe(picture, sequence));
                await pipe.WriteAsync(message, patience.Token).ConfigureAwait(false);
                await pipe.WriteAsync(picture.Bytes.AsMemory(0, picture.Size), patience.Token).ConfigureAwait(false);
            }
        }
        finally
        {
            picture?.Release();
        }
    }

    private static FrameHeader Describe(PictureBuffer picture, long sequence) => new(
        sequence,
        (long)((Int128)picture.CaptureTime * Stopwatch.Frequency / 1_000_000),
        picture.Width,
        picture.Height,
        Stride: picture.Width,
        picture.Matrix,
        picture.Range);

    /// <summary>Waits until there is something to tell that the client does not know yet, but not longer than it wants to.</summary>
    private async Task<(PictureBuffer? Picture, long Sequence)> WaitForPictureAsync(Client client, FrameRequest request)
    {
        var end = Environment.TickCount64 + (long)request.Patience.TotalMilliseconds;
        while (true)
        {
            var picture = pictures.Look(out var sequence, out var change);
            var isNews = picture is null ? client.HasPicture != false : sequence != request.LastSequence;
            var rest = end - Environment.TickCount64;
            if (isNews || rest <= 0)
            {
                return (picture, sequence);
            }

            picture?.Release();
            await Signal.WaitAsync(change, TimeSpan.FromMilliseconds(rest)).ConfigureAwait(false);
            _stopping.Token.ThrowIfCancellationRequested();
        }
    }

    private CancellationTokenSource CreatePatience()
    {
        var patience = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
        patience.CancelAfter(LongestSilence);
        return patience;
    }

    private void SetProblem(string? problem)
    {
        if (Problem != problem)
        {
            Problem = problem;
            changed();
        }
    }

    /// <summary>
    /// Only the user who runs the app, LocalService and SYSTEM. The two services may read and write, but not create
    /// further instances, so that they cannot stand in for the app.
    /// </summary>
    private static byte[] DescribeAccess()
    {
        using var user = WindowsIdentity.GetCurrent();
        var descriptor = new RawSecurityDescriptor($"D:P(A;;FA;;;{user.User})(A;;0x12019B;;;LS)(A;;0x12019B;;;SY)");
        var bytes = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(bytes, 0);
        return bytes;
    }

    /// <summary>Creates an instance of the pipe, which can serve one client.</summary>
    /// <param name="isFirst">Fail if there already is a pipe with this name.</param>
    private unsafe NamedPipeServerStream Open(bool isFirst)
    {
        fixed (byte* descriptor = _access)
        {
            var attributes = new SECURITY_ATTRIBUTES
            {
                nLength = (uint)sizeof(SECURITY_ATTRIBUTES),
                lpSecurityDescriptor = descriptor,
            };
            var mode = FILE_FLAGS_AND_ATTRIBUTES.PIPE_ACCESS_DUPLEX | FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_OVERLAPPED;
            if (isFirst)
            {
                mode |= FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_FIRST_PIPE_INSTANCE;
            }

            using var handle = PInvoke.CreateNamedPipe(
                $@"\\.\pipe\{name}",
                mode,
                NAMED_PIPE_MODE.PIPE_TYPE_BYTE | NAMED_PIPE_MODE.PIPE_REJECT_REMOTE_CLIENTS,
                PInvoke.PIPE_UNLIMITED_INSTANCES,
                BufferSize,
                BufferSize,
                0,
                attributes);
            if (handle.IsInvalid)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            var pipe = new SafePipeHandle(handle.DangerousGetHandle(), ownsHandle: true);
            handle.SetHandleAsInvalid();
            return new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: false, pipe);
        }
    }

    /// <summary>One instance of the virtual camera.</summary>
    private sealed class Client
    {
        private long _lastRequest;
        private volatile bool _isInUse;

        public Task Talk { get; set; } = Task.CompletedTask;

        /// <summary>What the client knows from the last answer. Null before the first one.</summary>
        public bool? HasPicture { get; set; }

        public bool IsViewer => _isInUse && Environment.TickCount64 - Interlocked.Read(ref _lastRequest) < ViewerLifetime.TotalMilliseconds;

        /// <returns>True if this makes a difference.</returns>
        public bool Note(bool isInUse)
        {
            var wasViewer = IsViewer;
            Interlocked.Exchange(ref _lastRequest, Environment.TickCount64);
            _isInUse = isInUse;
            return wasViewer != isInUse;
        }
    }
}
