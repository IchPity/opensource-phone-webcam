namespace PhoneWebcam.Core.Video;

/// <summary>
/// A decoded NV12 picture without gaps between its rows. The preview and all clients of the virtual camera share it;
/// nobody changes it, and it goes back to the pool when the last of them is done.
/// </summary>
internal sealed class PictureBuffer(PicturePool pool, int capacity)
{
    private int _users;

    /// <summary>Pinned, so that system calls can work on it directly.</summary>
    public byte[] Bytes { get; } = GC.AllocateUninitializedArray<byte>(capacity, pinned: true);

    public int Width { get; set; }

    public int Height { get; set; }

    public ColorMatrix Matrix { get; set; }

    public ColorRange Range { get; set; }

    /// <summary>When the phone took the picture, in microseconds on the clock of this PC. Zero if unknown.</summary>
    public long CaptureTime { get; set; }

    public int Size => SizeOf(Width, Height);

    public static int SizeOf(int width, int height) => width * height * 3 / 2;

    public Picture ToPicture(long sequence) => new()
    {
        Data = Bytes.AsSpan(0, Size),
        Width = Width,
        Height = Height,
        Stride = Width,
        Matrix = Matrix,
        Range = Range,
        Sequence = sequence,
    };

    /// <summary>Adds a user. Only allowed for somebody who knows that there still is one.</summary>
    public void Share() => Interlocked.Increment(ref _users);

    public void Release()
    {
        if (Interlocked.Decrement(ref _users) == 0)
        {
            pool.Return(this);
        }
    }
}

/// <summary>Reuses the memory of pictures, because each one has several megabytes.</summary>
internal sealed class PicturePool
{
    private const int MaxFree = 4;

    private readonly Lock _gate = new();
    private readonly Stack<PictureBuffer> _free = new();

    /// <returns>A buffer with one user, the caller.</returns>
    public PictureBuffer Rent(int width, int height)
    {
        var size = PictureBuffer.SizeOf(width, height);
        PictureBuffer? buffer;
        lock (_gate)
        {
            // Buffers of another size are left over from before a change of the resolution.
            while (_free.TryPop(out buffer) && buffer.Bytes.Length != size)
            {
            }
        }

        buffer ??= new PictureBuffer(this, size);
        buffer.Width = width;
        buffer.Height = height;
        buffer.Share();
        return buffer;
    }

    public void Return(PictureBuffer buffer)
    {
        lock (_gate)
        {
            if (_free.Count < MaxFree)
            {
                _free.Push(buffer);
            }
        }
    }
}
