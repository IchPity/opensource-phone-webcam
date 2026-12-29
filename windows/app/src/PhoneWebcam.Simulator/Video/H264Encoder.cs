using PhoneWebcam.Core.Video;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Media.MediaFoundation;
using Windows.Win32.System.Variant;

namespace PhoneWebcam.Simulator.Video;

/// <summary>Encodes NV12 pictures the way the phone does: H.264 without B-frames, one access unit per picture.</summary>
internal sealed unsafe class H264Encoder : IDisposable
{
    private readonly MediaFoundation _mediaFoundation = new();
    private readonly long _duration;
    private readonly int _outputSize;
    private IMFTransform* _transform;
    private ICodecAPI* _codec;
    private long _time;

    public H264Encoder(int width, int height, int fps, int kilobitsPerSecond)
    {
        _duration = TimeSpan.TicksPerSecond / fps;
        try
        {
            _transform = MediaFoundation.CreateTransform(SimulatorNative.CLSID_MSH264EncoderMFT);
            var interfaceId = ICodecAPI.IID_Guid;
            fixed (ICodecAPI** codec = &_codec)
            {
                _transform->QueryInterface(&interfaceId, (void**)codec).ThrowOnFailure();
            }

            Set<CODECAPI_AVLowLatencyMode>(true);
            Set<CODECAPI_AVEncCommonRateControlMode>((uint)eAVEncCommonRateControlMode.eAVEncCommonRateControlMode_CBR);
            Set<CODECAPI_AVEncCommonMeanBitRate>((uint)kilobitsPerSecond * 1000);
            Set<CODECAPI_AVEncMPVDefaultBPictureCount>(0);

            // Key frames only on request and after ten seconds, like the phone.
            Set<CODECAPI_AVEncMPVGOPSize>((uint)fps * 10);

            var output = CreateType(SimulatorNative.MFVideoFormat_H264, width, height, fps);
            output->SetUINT32(SimulatorNative.MF_MT_AVG_BITRATE, (uint)kilobitsPerSecond * 1000);
            output->SetUINT32(SimulatorNative.MF_MT_MPEG2_PROFILE, (uint)eAVEncH264VProfile.eAVEncH264VProfile_High);
            _transform->SetOutputType(0, output, 0);
            MediaFoundation.Release(ref output);

            var input = CreateType(SimulatorNative.MFVideoFormat_NV12, width, height, fps);
            _transform->SetInputType(0, input, 0);
            MediaFoundation.Release(ref input);

            _transform->GetOutputStreamInfo(0, out var info);
            _outputSize = Math.Max((int)info.cbSize, PictureBuffer.SizeOf(width, height));
            _transform->ProcessMessage(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Encodes one picture into an access unit in Annex B format.</summary>
    public byte[] Encode(ReadOnlySpan<byte> picture, bool forceKeyFrame, out bool isKeyFrame)
    {
        if (forceKeyFrame)
        {
            Set<CODECAPI_AVEncVideoForceKeyFrame>(1);
        }

        var input = MediaFoundation.CreateSample(picture);
        input->SetSampleTime(_time);
        input->SetSampleDuration(_duration);
        _time += _duration;
        _transform->ProcessInput(0, input, 0);
        MediaFoundation.Release(ref input);

        var sample = MediaFoundation.CreateSample(_outputSize);
        try
        {
            var output = new MFT_OUTPUT_DATA_BUFFER { pSample = sample };
            _transform->ProcessOutput(0, new ReadOnlySpan<MFT_OUTPUT_DATA_BUFFER>(in output), out _).ThrowOnFailure();
            isKeyFrame = sample->GetUINT32(SimulatorNative.MFSampleExtension_CleanPoint, out var clean).Succeeded && clean != 0;
            return Read(sample);
        }
        finally
        {
            MediaFoundation.Release(ref sample);
        }
    }

    public void Dispose()
    {
        MediaFoundation.Release(ref _codec);
        MediaFoundation.Release(ref _transform);
        _mediaFoundation.Dispose();
    }

    private static byte[] Read(IMFSample* sample)
    {
        IMFMediaBuffer* buffer = null;
        sample->ConvertToContiguousBuffer(&buffer);
        byte* data;
        uint length;
        buffer->Lock(&data, null, &length);
        var bytes = new ReadOnlySpan<byte>(data, (int)length).ToArray();
        buffer->Unlock();
        MediaFoundation.Release(ref buffer);
        return bytes;
    }

    private static IMFMediaType* CreateType(Guid subtype, int width, int height, int fps)
    {
        var type = MediaFoundation.CreateVideoType(subtype);
        type->SetUINT64(SimulatorNative.MF_MT_FRAME_SIZE, MediaFoundation.Pack(width, height));
        type->SetUINT64(SimulatorNative.MF_MT_FRAME_RATE, MediaFoundation.Pack(fps, 1));
        type->SetUINT64(SimulatorNative.MF_MT_PIXEL_ASPECT_RATIO, MediaFoundation.Pack(1, 1));
        type->SetUINT32(SimulatorNative.MF_MT_INTERLACE_MODE, (uint)MFVideoInterlaceMode.MFVideoInterlace_Progressive);
        type->SetUINT32(SimulatorNative.MF_MT_VIDEO_PRIMARIES, (uint)MFVideoPrimaries.MFVideoPrimaries_BT709);
        type->SetUINT32(SimulatorNative.MF_MT_TRANSFER_FUNCTION, (uint)MFVideoTransferFunction.MFVideoTransFunc_709);
        type->SetUINT32(SimulatorNative.MF_MT_YUV_MATRIX, (uint)MFVideoTransferMatrix.MFVideoTransferMatrix_BT709);
        type->SetUINT32(SimulatorNative.MF_MT_VIDEO_NOMINAL_RANGE, (uint)MFNominalRange.MFNominalRange_16_235);
        return type;
    }

    private void Set<TProperty>(uint value)
    {
        var variant = new VARIANT();
        variant.Anonymous.Anonymous.vt = VARENUM.VT_UI4;
        variant.Anonymous.Anonymous.Anonymous.ulVal = value;
        _codec->SetValue(typeof(TProperty).GUID, variant);
    }

    private void Set<TProperty>(bool value)
    {
        var variant = new VARIANT();
        variant.Anonymous.Anonymous.vt = VARENUM.VT_BOOL;
        variant.Anonymous.Anonymous.Anonymous.boolVal = value;
        _codec->SetValue(typeof(TProperty).GUID, variant);
    }
}
