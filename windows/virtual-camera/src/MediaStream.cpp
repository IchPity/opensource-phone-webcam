#include "pch.h"
#include "MediaStream.h"
#include "MediaSource.h"
#include "Trace.h"

namespace
{
    // Enough for programs that hold on to a few samples
    constexpr DWORD SampleCount = 10;
}

MediaStream::MediaStream(winrt::weak_ref<MediaSource> source, wil::com_ptr<IMFAttributes> sourceAttributes) :
    m_source(std::move(source)), m_sourceAttributes(std::move(sourceAttributes))
{
    THROW_IF_FAILED(MFCreateEventQueue(&m_events));

    THROW_IF_FAILED(MFCreateAttributes(&m_attributes, 4));
    THROW_IF_FAILED(m_attributes->SetGUID(MF_DEVICESTREAM_STREAM_CATEGORY, PINNAME_VIDEO_CAPTURE));
    THROW_IF_FAILED(m_attributes->SetUINT32(MF_DEVICESTREAM_STREAM_ID, Id));
    THROW_IF_FAILED(m_attributes->SetUINT32(MF_DEVICESTREAM_FRAMESERVER_SHARED, 1));
    THROW_IF_FAILED(m_attributes->SetUINT32(
        MF_DEVICESTREAM_ATTRIBUTE_FRAMESOURCE_TYPES, MFFrameSourceTypes::MFFrameSourceTypes_Color));

    std::vector<wil::com_ptr<IMFMediaType>> types;
    std::vector<IMFMediaType*> typePointers;
    for (const Format& format : OfferedFormats())
    {
        types.push_back(CreateMediaType(format));
        typePointers.push_back(types.back().get());
    }
    THROW_IF_FAILED(MFCreateStreamDescriptor(
        Id, static_cast<DWORD>(typePointers.size()), typePointers.data(), &m_descriptor));
    THROW_IF_FAILED(m_descriptor->GetMediaTypeHandler(&m_types));
    THROW_IF_FAILED(m_types->SetCurrentMediaType(typePointers.front()));

    // Windows looks for the attributes in both places
    THROW_IF_FAILED(m_attributes->CopyAllItems(m_descriptor.get()));
}

IFACEMETHODIMP MediaStream::BeginGetEvent(IMFAsyncCallback* callback, IUnknown* state) noexcept
{
    return m_events->BeginGetEvent(callback, state);
}

IFACEMETHODIMP MediaStream::EndGetEvent(IMFAsyncResult* result, IMFMediaEvent** event) noexcept
{
    return m_events->EndGetEvent(result, event);
}

IFACEMETHODIMP MediaStream::GetEvent(DWORD flags, IMFMediaEvent** event) noexcept
{
    return m_events->GetEvent(flags, event);
}

IFACEMETHODIMP MediaStream::QueueEvent(
    MediaEventType type, REFGUID extendedType, HRESULT status, const PROPVARIANT* value) noexcept
{
    return m_events->QueueEventParamVar(type, extendedType, status, value);
}

IFACEMETHODIMP MediaStream::GetMediaSource(IMFMediaSource** source) noexcept
{
    RETURN_HR_IF_NULL(E_POINTER, source);
    *source = nullptr;
    const std::scoped_lock lock(m_lock);
    const auto owner = m_source.get();
    RETURN_HR_IF(MF_E_SHUTDOWN, m_isShutdown || !owner);
    return owner->QueryInterface(IID_PPV_ARGS(source));
}

IFACEMETHODIMP MediaStream::GetStreamDescriptor(IMFStreamDescriptor** descriptor) noexcept
{
    RETURN_HR_IF_NULL(E_POINTER, descriptor);
    *descriptor = nullptr;
    const std::scoped_lock lock(m_lock);
    RETURN_HR_IF(MF_E_SHUTDOWN, m_isShutdown);
    m_descriptor.copy_to(descriptor);
    return S_OK;
}

IFACEMETHODIMP MediaStream::RequestSample(IUnknown* token) noexcept
try
{
    const std::scoped_lock lock(m_lock);
    RETURN_HR_IF(MF_E_SHUTDOWN, m_isShutdown);
    RETURN_HR_IF(MF_E_INVALIDREQUEST, m_state != MF_STREAM_STATE_RUNNING);
    m_pump->Request(token);
    return S_OK;
}
CATCH_RETURN()

IFACEMETHODIMP MediaStream::SetStreamState(MF_STREAM_STATE state) noexcept
try
{
    const std::scoped_lock lock(m_lock);
    RETURN_HR_IF(MF_E_SHUTDOWN, m_isShutdown);
    if (state == m_state)
    {
        return S_OK;
    }

    switch (state)
    {
    case MF_STREAM_STATE_RUNNING:
    {
        wil::com_ptr<IMFMediaType> type;
        RETURN_IF_FAILED(m_types->GetCurrentMediaType(&type));
        Run(type.get());
        return S_OK;
    }
    case MF_STREAM_STATE_PAUSED:
        RETURN_HR_IF(MF_E_INVALID_STATE_TRANSITION, m_state != MF_STREAM_STATE_RUNNING);
        m_state = MF_STREAM_STATE_PAUSED;
        return S_OK;
    case MF_STREAM_STATE_STOPPED:
        EndRun();
        return S_OK;
    default:
        return MF_E_INVALID_STATE_TRANSITION;
    }
}
CATCH_RETURN()

IFACEMETHODIMP MediaStream::GetStreamState(MF_STREAM_STATE* state) noexcept
{
    RETURN_HR_IF_NULL(E_POINTER, state);
    const std::scoped_lock lock(m_lock);
    RETURN_HR_IF(MF_E_SHUTDOWN, m_isShutdown);
    *state = m_state;
    return S_OK;
}

IMFAttributes* MediaStream::Attributes() const
{
    return m_attributes.get();
}

IMFStreamDescriptor* MediaStream::Descriptor() const
{
    return m_descriptor.get();
}

void MediaStream::SetAllocator(IUnknown* allocator)
{
    const std::scoped_lock lock(m_lock);
    THROW_HR_IF(MF_E_INVALIDREQUEST, m_pump != nullptr);
    m_allocator = wil::com_query<IMFVideoSampleAllocator>(allocator);
}

void MediaStream::Start(IMFMediaType* type)
{
    const std::scoped_lock lock(m_lock);
    Run(type);
    THROW_IF_FAILED(m_events->QueueEventParamVar(MEStreamStarted, GUID_NULL, S_OK, nullptr));
}

void MediaStream::Stop()
{
    const std::scoped_lock lock(m_lock);
    EndRun();
    THROW_IF_FAILED(m_events->QueueEventParamVar(MEStreamStopped, GUID_NULL, S_OK, nullptr));
}

void MediaStream::Shutdown() noexcept
{
    const std::scoped_lock lock(m_lock);
    if (!m_isShutdown)
    {
        EndRun();
        m_allocator.reset();
        LOG_IF_FAILED(m_events->Shutdown());
        m_isShutdown = true;
    }
}

void MediaStream::Run(IMFMediaType* type)
{
    const Format format = FindFormat(type);
    if (!m_pump || format != m_format)
    {
        EndRun();
        if (!m_allocator)
        {
            THROW_IF_FAILED(MFCreateVideoSampleAllocatorEx(IID_PPV_ARGS(&m_allocator)));
        }
        THROW_IF_FAILED(m_allocator->InitializeSampleAllocator(SampleCount, type));
        m_pump = std::make_unique<SamplePump>(format, m_allocator, m_events, FindPipe(m_sourceAttributes.get()));
        m_format = format;
        TRACE("Start", TraceLoggingBoolean(format.IsYuy2(), "isYuy2"), TraceLoggingUInt32(format.width, "width"),
            TraceLoggingUInt32(format.height, "height"), TraceLoggingUInt32(format.rate, "rate"));
    }
    m_state = MF_STREAM_STATE_RUNNING;
}

void MediaStream::EndRun() noexcept
{
    if (m_pump)
    {
        m_pump.reset();
        LOG_IF_FAILED(m_allocator->UninitializeSampleAllocator());
        TRACE("Stop");
    }
    m_state = MF_STREAM_STATE_STOPPED;
}
