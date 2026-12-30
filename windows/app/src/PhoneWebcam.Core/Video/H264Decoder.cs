using PhoneWebcam.Core.Protocol;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.MediaFoundation;

namespace PhoneWebcam.Core.Video;

/// <summary>
/// Decodes H.264 with the decoder that is part of Windows. In its low-latency mode it returns each picture
/// right after the data for it, which works because the phone sends no B-frames.
/// </summary>
internal sealed unsafe class H264Decoder : IDisposable
{
    private readonly MediaFoundation _mediaFoundation = new();
    private readonly PicturePool _pool;
    private IMFTransform* _transform;
    private IMFSample* _output;
    private Layout _layout;

    public H264Decoder(PicturePool pool)
    {
        _pool = pool;
        try
        {
            _transform = MediaFoundation.CreateTransform(PInvoke.CLSID_MSH264DecoderMFT);
            IMFAttributes* attributes = null;
            _transform->GetAttributes(&attributes);
            attributes->SetUINT32(PInvoke.MF_LOW_LATENCY, 1);
            MediaFoundation.Release(ref attributes);

            var input = MediaFoundation.CreateVideoType(PInvoke.MFVideoFormat_H264);
            _transform->SetInputType(0, input, 0);
            MediaFoundation.Release(ref input);

            ChooseOutput();
            _transform->ProcessMessage(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Decodes one access unit.</summary>
    /// <param name="captureTime">See <see cref="PictureBuffer.CaptureTime"/>.</param>
    /// <param name="isDamaged">The decoder cannot go on. Only a new one with a key frame helps.</param>
    /// <returns>
    /// The picture, which the caller has to release. Null if it is damaged, or if the decoder only returns it
    /// together with the next one. On a busy PC this happens to the very first picture.
    /// </returns>
    public PictureBuffer? Decode(ReadOnlySpan<byte> accessUnit, long captureTime, out bool isDamaged)
    {
        var input = MediaFoundation.CreateSample(accessUnit);
        input->SetSampleTime(captureTime * TimeSpan.TicksPerMicrosecond);
        isDamaged = _transform->ProcessInput(0, input, 0).Failed;
        MediaFoundation.Release(ref input);

        PictureBuffer? newest = null;
        while (!isDamaged)
        {
            MakeEmpty(_output);
            var output = new MFT_OUTPUT_DATA_BUFFER { pSample = _output };
            var result = _transform->ProcessOutput(0, new ReadOnlySpan<MFT_OUTPUT_DATA_BUFFER>(in output), out _);
            MediaFoundation.Release(ref output.pEvents);

            if (result == HRESULT.MF_E_TRANSFORM_NEED_MORE_INPUT)
            {
                break;
            }

            if (result == HRESULT.MF_E_TRANSFORM_STREAM_CHANGE)
            {
                isDamaged = !ChooseOutput();
            }
            else
            {
                newest?.Release();
                newest = result.Succeeded ? Read() : null;
                isDamaged = newest is null;
            }
        }

        return newest;
    }

    public void Dispose()
    {
        MediaFoundation.Release(ref _output);
        MediaFoundation.Release(ref _transform);
        _mediaFoundation.Dispose();
    }

    // The decoder refuses a sample that still looks filled.
    private static void MakeEmpty(IMFSample* sample)
    {
        IMFMediaBuffer* buffer = null;
        sample->DeleteAllItems();
        sample->GetBufferByIndex(0, &buffer);
        buffer->SetCurrentLength(0);
        MediaFoundation.Release(ref buffer);
    }

    /// <summary>Chooses NV12 and learns the size and the colors, at the start and when the stream changes them.</summary>
    /// <returns>False if the decoder does not offer NV12 for this stream.</returns>
    private bool ChooseOutput()
    {
        IMFMediaType* type = null;
        for (uint index = 0; _transform->GetOutputAvailableType(0, index, &type).Succeeded; index++)
        {
            try
            {
                type->GetGUID(PInvoke.MF_MT_SUBTYPE, out var subtype);
                if (subtype == PInvoke.MFVideoFormat_NV12)
                {
                    _transform->SetOutputType(0, type, 0);
                    _layout = Layout.Of(type);
                    _transform->GetOutputStreamInfo(0, out var info);
                    MediaFoundation.Release(ref _output);
                    _output = MediaFoundation.CreateSample((int)info.cbSize);
                    return true;
                }
            }
            finally
            {
                MediaFoundation.Release(ref type);
            }
        }

        return false;
    }

    /// <summary>Copies the visible part of the decoded picture into a buffer of our own.</summary>
    private PictureBuffer? Read()
    {
        // The decoder hides damage as well as it can. Such a picture is not worth showing.
        if (_output->GetUINT32(PInvoke.MFSampleExtension_FrameCorruption, out var damaged).Succeeded && damaged != 0)
        {
            return null;
        }

        IMFMediaBuffer* buffer = null;
        _output->GetBufferByIndex(0, &buffer);
        byte* data;
        uint length;
        buffer->Lock(&data, null, &length);
        try
        {
            if (!_layout.FitsInto(length))
            {
                return null;
            }

            var picture = _pool.Rent(_layout.Width, _layout.Height);
            _layout.CopyVisible(data, picture.Bytes);
            picture.Matrix = _layout.Matrix;
            picture.Range = _layout.Range;
            _output->GetSampleTime(out var time);
            picture.CaptureTime = time / TimeSpan.TicksPerMicrosecond;
            return picture;
        }
        finally
        {
            buffer->Unlock();
            MediaFoundation.Release(ref buffer);
        }
    }

    /// <summary>Where the visible picture is in the memory of the decoder, which works with whole blocks of 16 pixels.</summary>
    private readonly record struct Layout(
        int Left, int Top, int Width, int Height, int Stride, int CodedHeight, ColorMatrix Matrix, ColorRange Range)
    {
        public static Layout Of(IMFMediaType* type)
        {
            type->GetUINT64(PInvoke.MF_MT_FRAME_SIZE, out var size);
            var codedWidth = (int)(size >> 32);
            var codedHeight = (int)(uint)size;

            MFVideoArea area = default;
            var areaBytes = new Span<byte>(&area, sizeof(MFVideoArea));
            if (type->GetBlob(PInvoke.MF_MT_MINIMUM_DISPLAY_APERTURE, areaBytes).Failed)
            {
                area.Area = new SIZE(codedWidth, codedHeight);
            }

            var stride = type->GetUINT32(PInvoke.MF_MT_DEFAULT_STRIDE, out var value).Succeeded ? (int)value : codedWidth;
            var isBt601 = type->GetUINT32(PInvoke.MF_MT_YUV_MATRIX, out value).Succeeded
                          && value == (uint)MFVideoTransferMatrix.MFVideoTransferMatrix_BT601;
            var isFull = type->GetUINT32(PInvoke.MF_MT_VIDEO_NOMINAL_RANGE, out value).Succeeded
                         && value == (uint)MFNominalRange.MFNominalRange_0_255;
            return new Layout(
                area.OffsetX.value,
                area.OffsetY.value,
                area.Area.cx,
                area.Area.cy,
                stride,
                codedHeight,
                isBt601 ? ColorMatrix.Bt601 : ColorMatrix.Bt709,
                isFull ? ColorRange.Full : ColorRange.Limited);
        }

        public bool FitsInto(uint length) =>
            Plausibility.IsPictureSize(Width, Height)
            && Left >= 0 && Top >= 0 && Left % 2 == 0 && Top % 2 == 0
            && Left + Width <= Stride && Top + Height <= CodedHeight
            && (long)Stride * CodedHeight * 3 / 2 <= length;

        public void CopyVisible(byte* source, byte[] target)
        {
            var luma = source + (Top * Stride) + Left;
            var chroma = source + (CodedHeight * Stride) + (Top / 2 * Stride) + Left;
            CopyRows(luma, target, Height);
            CopyRows(chroma, target.AsSpan(Width * Height), Height / 2);
        }

        private void CopyRows(byte* source, Span<byte> target, int rows)
        {
            if (Stride == Width)
            {
                new ReadOnlySpan<byte>(source, Width * rows).CopyTo(target);
                return;
            }

            for (var row = 0; row < rows; row++)
            {
                new ReadOnlySpan<byte>(source + (row * Stride), Width).CopyTo(target[(row * Width)..]);
            }
        }
    }
}
