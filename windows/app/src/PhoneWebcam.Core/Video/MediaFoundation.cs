using Windows.Win32;
using Windows.Win32.Media.MediaFoundation;
using Windows.Win32.System.Com;

namespace PhoneWebcam.Core.Video;

/// <summary>Keeps Media Foundation running as long as somebody uses it, and hides its less pleasant details.</summary>
internal sealed unsafe class MediaFoundation : IDisposable
{
    public MediaFoundation() => PInvoke.MFStartup(PInvoke.MF_VERSION, 0).ThrowOnFailure();

    public void Dispose() => PInvoke.MFShutdown();

    /// <summary>Two numbers in one attribute, as Media Foundation stores sizes and frame rates.</summary>
    public static ulong Pack(int high, int low) => ((ulong)(uint)high << 32) | (uint)low;

    public static IMFTransform* CreateTransform(Guid classId)
    {
        var interfaceId = IMFTransform.IID_Guid;
        void* transform = null;
        PInvoke.CoCreateInstance(&classId, null, CLSCTX.CLSCTX_INPROC_SERVER, &interfaceId, &transform).ThrowOnFailure();
        return (IMFTransform*)transform;
    }

    public static IMFMediaType* CreateVideoType(Guid subtype)
    {
        IMFMediaType* type = null;
        PInvoke.MFCreateMediaType(&type).ThrowOnFailure();
        type->SetGUID(PInvoke.MF_MT_MAJOR_TYPE, PInvoke.MFMediaType_Video);
        type->SetGUID(PInvoke.MF_MT_SUBTYPE, subtype);
        return type;
    }

    /// <summary>Creates a sample with one empty buffer.</summary>
    public static IMFSample* CreateSample(int capacity)
    {
        IMFSample* sample = null;
        IMFMediaBuffer* buffer = null;
        PInvoke.MFCreateSample(&sample).ThrowOnFailure();
        PInvoke.MFCreateMemoryBuffer((uint)capacity, &buffer).ThrowOnFailure();
        sample->AddBuffer(buffer);
        Release(ref buffer);
        return sample;
    }

    public static IMFSample* CreateSample(ReadOnlySpan<byte> content)
    {
        var sample = CreateSample(content.Length);
        IMFMediaBuffer* buffer = null;
        sample->GetBufferByIndex(0, &buffer);
        byte* data;
        buffer->Lock(&data, null, null);
        content.CopyTo(new Span<byte>(data, content.Length));
        buffer->Unlock();
        buffer->SetCurrentLength((uint)content.Length);
        Release(ref buffer);
        return sample;
    }

    public static void Release<T>(ref T* pointer)
        where T : unmanaged
    {
        if (pointer is not null)
        {
            ((IUnknown*)pointer)->Release();
            pointer = null;
        }
    }
}
