#pragma once

#include "Formats.h"
#include "SamplePump.h"

class MediaSource;

template <>
inline bool winrt::is_guid_of<IMFMediaStream2>(const winrt::guid& id) noexcept
{
    return winrt::is_guid_of<IMFMediaStream2, IMFMediaStream, IMFMediaEventGenerator>(id);
}

// The only stream of the camera
class MediaStream : public winrt::implements<MediaStream, IMFMediaStream2>
{
public:
    static constexpr DWORD Id = 0;

    // The source owns the stream, so the stream must not keep the source alive
    MediaStream(winrt::weak_ref<MediaSource> source, wil::com_ptr<IMFAttributes> sourceAttributes);

    // IMFMediaEventGenerator
    IFACEMETHODIMP BeginGetEvent(IMFAsyncCallback* callback, IUnknown* state) noexcept override;
    IFACEMETHODIMP EndGetEvent(IMFAsyncResult* result, IMFMediaEvent** event) noexcept override;
    IFACEMETHODIMP GetEvent(DWORD flags, IMFMediaEvent** event) noexcept override;
    IFACEMETHODIMP QueueEvent(
        MediaEventType type, REFGUID extendedType, HRESULT status, const PROPVARIANT* value) noexcept override;

    // IMFMediaStream
    IFACEMETHODIMP GetMediaSource(IMFMediaSource** source) noexcept override;
    IFACEMETHODIMP GetStreamDescriptor(IMFStreamDescriptor** descriptor) noexcept override;
    IFACEMETHODIMP RequestSample(IUnknown* token) noexcept override;

    // IMFMediaStream2
    IFACEMETHODIMP SetStreamState(MF_STREAM_STATE state) noexcept override;
    IFACEMETHODIMP GetStreamState(MF_STREAM_STATE* state) noexcept override;

    // For the source. These throw if something fails.
    IMFAttributes* Attributes() const;
    IMFStreamDescriptor* Descriptor() const;
    void SetAllocator(IUnknown* allocator);
    void Start(IMFMediaType* type);
    void Stop();
    void Shutdown() noexcept;

private:
    void Run(IMFMediaType* type);
    void EndRun() noexcept;

    const winrt::weak_ref<MediaSource> m_source;
    const wil::com_ptr<IMFAttributes> m_sourceAttributes;
    wil::com_ptr<IMFAttributes> m_attributes;
    wil::com_ptr<IMFStreamDescriptor> m_descriptor;
    wil::com_ptr<IMFMediaTypeHandler> m_types;
    wil::com_ptr<IMFMediaEventQueue> m_events; // Safe to use without the lock, also after its shutdown

    std::mutex m_lock; // Protects everything below
    bool m_isShutdown = false;
    MF_STREAM_STATE m_state = MF_STREAM_STATE_STOPPED;
    Format m_format{};
    wil::com_ptr<IMFVideoSampleAllocator> m_allocator;
    std::unique_ptr<SamplePump> m_pump; // Exists while the stream runs or pauses
};
