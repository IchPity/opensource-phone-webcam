#pragma once

#include "MediaStream.h"

template <>
inline bool winrt::is_guid_of<IMFMediaSourceEx>(const winrt::guid& id) noexcept
{
    return winrt::is_guid_of<IMFMediaSourceEx, IMFMediaSource, IMFMediaEventGenerator>(id);
}

// The camera as the camera service of Windows sees it. IInspectable makes weak references possible.
class MediaSource : public winrt::implements<MediaSource, winrt::Windows::Foundation::IInspectable, IMFMediaSourceEx,
                        IMFGetService, IKsControl, IMFSampleAllocatorControl>
{
public:
    static winrt::com_ptr<MediaSource> Create(IMFAttributes* activatorAttributes);
    ~MediaSource();

    bool IsShutdown();

    // IMFMediaEventGenerator
    IFACEMETHODIMP BeginGetEvent(IMFAsyncCallback* callback, IUnknown* state) noexcept override;
    IFACEMETHODIMP EndGetEvent(IMFAsyncResult* result, IMFMediaEvent** event) noexcept override;
    IFACEMETHODIMP GetEvent(DWORD flags, IMFMediaEvent** event) noexcept override;
    IFACEMETHODIMP QueueEvent(
        MediaEventType type, REFGUID extendedType, HRESULT status, const PROPVARIANT* value) noexcept override;

    // IMFMediaSource
    IFACEMETHODIMP GetCharacteristics(DWORD* characteristics) noexcept override;
    IFACEMETHODIMP CreatePresentationDescriptor(IMFPresentationDescriptor** descriptor) noexcept override;
    IFACEMETHODIMP Start(IMFPresentationDescriptor* descriptor, const GUID* timeFormat,
        const PROPVARIANT* startPosition) noexcept override;
    IFACEMETHODIMP Stop() noexcept override;
    IFACEMETHODIMP Pause() noexcept override;
    IFACEMETHODIMP Shutdown() noexcept override;

    // IMFMediaSourceEx
    IFACEMETHODIMP GetSourceAttributes(IMFAttributes** attributes) noexcept override;
    IFACEMETHODIMP GetStreamAttributes(DWORD streamId, IMFAttributes** attributes) noexcept override;
    IFACEMETHODIMP SetD3DManager(IUnknown* manager) noexcept override;

    // IMFGetService
    IFACEMETHODIMP GetService(REFGUID service, REFIID iid, void** object) noexcept override;

    // IKsControl
    IFACEMETHODIMP_(NTSTATUS)
    KsProperty(PKSPROPERTY property, ULONG propertyLength, void* data, ULONG dataLength,
        ULONG* bytesReturned) noexcept override;
    IFACEMETHODIMP_(NTSTATUS)
    KsMethod(PKSMETHOD method, ULONG methodLength, void* data, ULONG dataLength,
        ULONG* bytesReturned) noexcept override;
    IFACEMETHODIMP_(NTSTATUS)
    KsEvent(PKSEVENT event, ULONG eventLength, void* data, ULONG dataLength, ULONG* bytesReturned) noexcept override;

    // IMFSampleAllocatorControl
    IFACEMETHODIMP SetDefaultAllocator(DWORD streamId, IUnknown* allocator) noexcept override;
    IFACEMETHODIMP GetAllocatorUsage(
        DWORD streamId, DWORD* inputStreamId, MFSampleAllocatorUsage* usage) noexcept override;

private:
    void Initialize(IMFAttributes* activatorAttributes);

    wil::com_ptr<IMFMediaEventQueue> m_events; // Safe to use without the lock, also after its shutdown
    wil::com_ptr<IMFAttributes> m_attributes;
    wil::com_ptr<IMFPresentationDescriptor> m_descriptor;
    winrt::com_ptr<MediaStream> m_stream;

    std::mutex m_lock; // Serializes the changes of state
    bool m_isShutdown = false;
    bool m_isStreamSelected = false;
};
