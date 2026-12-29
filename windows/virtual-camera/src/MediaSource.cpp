#include "pch.h"
#include "MediaSource.h"

winrt::com_ptr<MediaSource> MediaSource::Create(IMFAttributes* activatorAttributes)
{
    auto source = winrt::make_self<MediaSource>();
    source->Initialize(activatorAttributes);
    return source;
}

void MediaSource::Initialize(IMFAttributes* activatorAttributes)
{
    THROW_IF_FAILED(MFCreateEventQueue(&m_events));
    THROW_IF_FAILED(MFCreateAttributes(&m_attributes, 0));
    // The camera service passes information on the program that uses the camera this way
    THROW_IF_FAILED(activatorAttributes->CopyAllItems(m_attributes.get()));

    m_stream = winrt::make_self<MediaStream>(get_weak(), m_attributes);
    IMFStreamDescriptor* stream = m_stream->Descriptor();
    THROW_IF_FAILED(MFCreatePresentationDescriptor(1, &stream, &m_descriptor));
    THROW_IF_FAILED(m_descriptor->SelectStream(0));
}

// Ends the threads of the stream even if a program forgets the shutdown
MediaSource::~MediaSource()
{
    if (m_stream)
    {
        Shutdown();
    }
}

bool MediaSource::IsShutdown()
{
    const std::scoped_lock lock(m_lock);
    return m_isShutdown;
}

IFACEMETHODIMP MediaSource::BeginGetEvent(IMFAsyncCallback* callback, IUnknown* state) noexcept
{
    return m_events->BeginGetEvent(callback, state);
}

IFACEMETHODIMP MediaSource::EndGetEvent(IMFAsyncResult* result, IMFMediaEvent** event) noexcept
{
    return m_events->EndGetEvent(result, event);
}

IFACEMETHODIMP MediaSource::GetEvent(DWORD flags, IMFMediaEvent** event) noexcept
{
    return m_events->GetEvent(flags, event);
}

IFACEMETHODIMP MediaSource::QueueEvent(
    MediaEventType type, REFGUID extendedType, HRESULT status, const PROPVARIANT* value) noexcept
{
    return m_events->QueueEventParamVar(type, extendedType, status, value);
}

IFACEMETHODIMP MediaSource::GetCharacteristics(DWORD* characteristics) noexcept
{
    RETURN_HR_IF_NULL(E_POINTER, characteristics);
    const std::scoped_lock lock(m_lock);
    RETURN_HR_IF(MF_E_SHUTDOWN, m_isShutdown);
    *characteristics = MFMEDIASOURCE_IS_LIVE;
    return S_OK;
}

IFACEMETHODIMP MediaSource::CreatePresentationDescriptor(IMFPresentationDescriptor** descriptor) noexcept
{
    RETURN_HR_IF_NULL(E_POINTER, descriptor);
    *descriptor = nullptr;
    const std::scoped_lock lock(m_lock);
    RETURN_HR_IF(MF_E_SHUTDOWN, m_isShutdown);
    return m_descriptor->Clone(descriptor);
}

IFACEMETHODIMP MediaSource::Start(
    IMFPresentationDescriptor* descriptor, const GUID* timeFormat, const PROPVARIANT* startPosition) noexcept
try
{
    RETURN_HR_IF_NULL(E_POINTER, descriptor);
    RETURN_HR_IF_NULL(E_POINTER, startPosition);
    RETURN_HR_IF(MF_E_UNSUPPORTED_TIME_FORMAT, timeFormat && *timeFormat != GUID_NULL);

    const std::scoped_lock lock(m_lock);
    RETURN_HR_IF(MF_E_SHUTDOWN, m_isShutdown);

    DWORD count = 0;
    THROW_IF_FAILED(descriptor->GetStreamDescriptorCount(&count));
    RETURN_HR_IF(E_INVALIDARG, count != 1);
    BOOL isSelected = FALSE;
    wil::com_ptr<IMFStreamDescriptor> stream;
    THROW_IF_FAILED(descriptor->GetStreamDescriptorByIndex(0, &isSelected, &stream));
    DWORD id = 0;
    THROW_IF_FAILED(stream->GetStreamIdentifier(&id));
    RETURN_HR_IF(MF_E_INVALIDSTREAMNUMBER, id != MediaStream::Id);

    if (isSelected)
    {
        wil::com_ptr<IMFMediaTypeHandler> types;
        THROW_IF_FAILED(stream->GetMediaTypeHandler(&types));
        wil::com_ptr<IMFMediaType> type;
        THROW_IF_FAILED(types->GetCurrentMediaType(&type));
        m_stream->Start(type.get());
        THROW_IF_FAILED(m_events->QueueEventParamUnk(m_isStreamSelected ? MEUpdatedStream : MENewStream, GUID_NULL,
            S_OK, static_cast<IMFMediaStream2*>(m_stream.get())));
    }
    else if (m_isStreamSelected)
    {
        m_stream->Stop();
    }
    m_isStreamSelected = isSelected;

    PROPVARIANT time{ .vt = VT_I8 };
    time.hVal.QuadPart = MFGetSystemTime();
    THROW_IF_FAILED(m_events->QueueEventParamVar(MESourceStarted, GUID_NULL, S_OK, &time));
    return S_OK;
}
CATCH_RETURN()

IFACEMETHODIMP MediaSource::Stop() noexcept
try
{
    const std::scoped_lock lock(m_lock);
    RETURN_HR_IF(MF_E_SHUTDOWN, m_isShutdown);
    if (m_isStreamSelected)
    {
        m_stream->Stop();
        m_isStreamSelected = false;
    }
    THROW_IF_FAILED(m_events->QueueEventParamVar(MESourceStopped, GUID_NULL, S_OK, nullptr));
    return S_OK;
}
CATCH_RETURN()

// A live picture cannot be paused
IFACEMETHODIMP MediaSource::Pause() noexcept
{
    const std::scoped_lock lock(m_lock);
    return m_isShutdown ? MF_E_SHUTDOWN : MF_E_INVALID_STATE_TRANSITION;
}

IFACEMETHODIMP MediaSource::Shutdown() noexcept
{
    const std::scoped_lock lock(m_lock);
    if (!m_isShutdown)
    {
        m_stream->Shutdown();
        LOG_IF_FAILED(m_events->Shutdown());
        m_isShutdown = true;
    }
    return S_OK;
}

IFACEMETHODIMP MediaSource::GetSourceAttributes(IMFAttributes** attributes) noexcept
{
    RETURN_HR_IF_NULL(E_POINTER, attributes);
    *attributes = nullptr;
    const std::scoped_lock lock(m_lock);
    RETURN_HR_IF(MF_E_SHUTDOWN, m_isShutdown);
    m_attributes.copy_to(attributes);
    return S_OK;
}

IFACEMETHODIMP MediaSource::GetStreamAttributes(DWORD streamId, IMFAttributes** attributes) noexcept
{
    RETURN_HR_IF_NULL(E_POINTER, attributes);
    *attributes = nullptr;
    const std::scoped_lock lock(m_lock);
    RETURN_HR_IF(MF_E_SHUTDOWN, m_isShutdown);
    RETURN_HR_IF(MF_E_INVALIDSTREAMNUMBER, streamId != MediaStream::Id);
    return wil::com_copy_to_nothrow(m_stream->Attributes(), attributes);
}

// The pictures come through a pipe into ordinary memory, so there is nothing to gain from the graphics card
IFACEMETHODIMP MediaSource::SetD3DManager(IUnknown*) noexcept
{
    return E_NOTIMPL;
}

IFACEMETHODIMP MediaSource::GetService(REFGUID, REFIID, void** object) noexcept
{
    RETURN_HR_IF_NULL(E_POINTER, object);
    *object = nullptr;
    return MF_E_UNSUPPORTED_SERVICE;
}

// The camera has no controls of its own: the phone and the Windows app set zoom, focus and so on
IFACEMETHODIMP_(NTSTATUS)
MediaSource::KsProperty(PKSPROPERTY, ULONG, void*, ULONG, ULONG*) noexcept
{
    return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND);
}

IFACEMETHODIMP_(NTSTATUS)
MediaSource::KsMethod(PKSMETHOD, ULONG, void*, ULONG, ULONG*) noexcept
{
    return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND);
}

IFACEMETHODIMP_(NTSTATUS)
MediaSource::KsEvent(PKSEVENT, ULONG, void*, ULONG, ULONG*) noexcept
{
    return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND);
}

IFACEMETHODIMP MediaSource::SetDefaultAllocator(DWORD streamId, IUnknown* allocator) noexcept
try
{
    RETURN_HR_IF_NULL(E_POINTER, allocator);
    const std::scoped_lock lock(m_lock);
    RETURN_HR_IF(MF_E_SHUTDOWN, m_isShutdown);
    RETURN_HR_IF(MF_E_INVALIDSTREAMNUMBER, streamId != MediaStream::Id);
    m_stream->SetAllocator(allocator);
    return S_OK;
}
CATCH_RETURN()

IFACEMETHODIMP MediaSource::GetAllocatorUsage(
    DWORD streamId, DWORD* inputStreamId, MFSampleAllocatorUsage* usage) noexcept
{
    RETURN_HR_IF_NULL(E_POINTER, inputStreamId);
    RETURN_HR_IF_NULL(E_POINTER, usage);
    const std::scoped_lock lock(m_lock);
    RETURN_HR_IF(MF_E_SHUTDOWN, m_isShutdown);
    RETURN_HR_IF(MF_E_INVALIDSTREAMNUMBER, streamId != MediaStream::Id);
    *inputStreamId = streamId;
    *usage = MFSampleAllocatorUsage_UsesProvidedAllocator;
    return S_OK;
}
