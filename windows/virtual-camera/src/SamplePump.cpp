#include "pch.h"
#include "SamplePump.h"
#include "Placeholder.h"
#include "Trace.h"

namespace
{
    constexpr LONGLONG Millisecond = 10'000;

    // How long the first sample waits for the app, so that the placeholder does not flash up before the first picture
    constexpr LONGLONG FirstAnswerTime = 250 * Millisecond;

    // When to send the last picture again. Doing it earlier would delay the next one, which may just be a little late.
    constexpr LONGLONG RepeatTime = 100 * Millisecond;

    // When to try again if the program still holds all samples
    constexpr LONGLONG NoSampleDelay = 5 * Millisecond;
}

SamplePump::SamplePump(const Format& format, wil::com_ptr<IMFVideoSampleAllocator> allocator,
    wil::com_ptr<IMFMediaEventQueue> events, PipeAddress pipe) :
    m_format(format),
    m_allocator(std::move(allocator)),
    m_events(std::move(events)),
    m_start(MFGetSystemTime()),
    // Pictures from a phone never arrive evenly. This much of the interval a sample may be early. Because the time is
    // taken off the next interval, the rate is still right on average.
    m_tolerance(format.Interval() * 3 / 10),
    m_earliest(m_start),
    m_converter(format),
    // The usual resolution of up to 16 ms is too coarse for 60 fps
    m_timer(THROW_LAST_ERROR_IF_NULL(
        CreateWaitableTimerExW(nullptr, nullptr, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS))),
    m_client(std::move(pipe), [this](Picture* picture) { Show(picture); })
{
    m_thread = std::thread([this] { Run(); });
}

SamplePump::~SamplePump()
{
    {
        const std::scoped_lock lock(m_lock);
        m_stop = true;
    }
    m_wake.SetEvent();
    m_thread.join();

    const double delay = m_statistics.totalDelay / std::max(m_statistics.pictures, 1u);
    TRACE("Statistics", TraceLoggingUInt32(m_statistics.pictures, "pictures"),
        TraceLoggingUInt32(m_statistics.repetitions, "repetitions"),
        TraceLoggingUInt32(m_statistics.placeholders, "placeholders"),
        TraceLoggingFloat64(delay, "averageDelayInMilliseconds"));
}

void SamplePump::Request(IUnknown* token)
{
    {
        const std::scoped_lock lock(m_lock);
        m_requests.emplace_back(token);
    }
    m_wake.SetEvent();
}

// Called on the thread of m_client
void SamplePump::Show(Picture* picture)
{
    {
        const std::scoped_lock lock(m_lock);
        m_content = picture ? Content::Phone : Content::Placeholder;
        m_isNew = picture != nullptr;
        if (picture)
        {
            std::swap(m_next, *picture);
        }
    }
    m_wake.SetEvent();
}

void SamplePump::Run() noexcept
{
    SetThreadDescription(GetCurrentThread(), L"Phone webcam: samples");
    while (WaitUntilDue())
    {
        const HRESULT result = wil::ResultFromException([&] { AnswerRequest(); });
        if (FAILED(result))
        {
            LOG_IF_FAILED(m_events->QueueEventParamVar(MEError, GUID_NULL, result, nullptr));
        }
    }
}

// Returns false when the thread has to end
bool SamplePump::WaitUntilDue()
{
    const HANDLE handles[] = { m_wake.get(), m_timer.get() };
    for (;;)
    {
        DWORD handleCount = 1; // The timer only matters while a request is waiting
        {
            const std::scoped_lock lock(m_lock);
            if (m_stop)
            {
                return false;
            }
            if (!m_requests.empty())
            {
                const LONGLONG remaining = DueTime() - MFGetSystemTime();
                if (remaining <= 0)
                {
                    return true;
                }
                const LARGE_INTEGER relativeTime{ .QuadPart = -remaining };
                LOG_IF_WIN32_BOOL_FALSE(SetWaitableTimer(m_timer.get(), &relativeTime, 0, nullptr, nullptr, FALSE));
                handleCount = 2;
            }
        }
        WaitForMultipleObjects(handleCount, handles, FALSE, INFINITE);
    }
}

LONGLONG SamplePump::DueTime() const
{
    if (m_isNew)
    {
        return m_earliest;
    }

    // Aim at the middle of the tolerance, so that the pace stays even when this thread wakes up a little late
    const LONGLONG regular = m_earliest + m_tolerance / 2;
    switch (m_content)
    {
    case Content::Unknown:
        return std::max(regular, m_start + FirstAnswerTime);
    case Content::Phone:
        return std::max(regular, m_lastNew + RepeatTime);
    default:
        return regular;
    }
}

void SamplePump::AnswerRequest()
{
    wil::com_ptr<IMFSample> sample;
    const HRESULT result = m_allocator->AllocateSample(&sample);
    if (result == MF_E_SAMPLEALLOCATOR_EMPTY)
    {
        m_earliest = MFGetSystemTime() + NoSampleDelay;
        return;
    }

    wil::com_ptr<IUnknown> token;
    bool isNew = false;
    bool isFromPhone = false;
    {
        const std::scoped_lock lock(m_lock);
        token = std::move(m_requests.front());
        m_requests.pop_front();
        isNew = std::exchange(m_isNew, false);
        isFromPhone = m_content == Content::Phone;
        if (isNew)
        {
            std::swap(m_picture, m_next);
        }
    }
    THROW_IF_FAILED(result);
    if (!isFromPhone && m_placeholder.pixels.empty())
    {
        m_placeholder = DrawPlaceholder(m_format);
    }

    // Not earlier, because drawing the first placeholder takes longer than the time between two frames
    const LONGLONG now = MFGetSystemTime();
    m_earliest = std::max(m_earliest, now - m_tolerance) + m_format.Interval();

    if (isNew)
    {
        m_lastNew = now;
        CountNewPicture();
    }
    else if (isFromPhone)
    {
        ++m_statistics.repetitions;
    }
    else
    {
        ++m_statistics.placeholders;
    }
    Fill(sample.get(), isFromPhone ? m_picture : m_placeholder);

    THROW_IF_FAILED(sample->SetSampleTime(now));
    THROW_IF_FAILED(sample->SetSampleDuration(m_format.Interval()));
    if (token)
    {
        THROW_IF_FAILED(sample->SetUnknown(MFSampleExtension_Token, token.get()));
    }
    THROW_IF_FAILED(m_events->QueueEventParamUnk(MEMediaSample, GUID_NULL, S_OK, sample.get()));
}

void SamplePump::CountNewPicture()
{
    ++m_statistics.pictures;
    if (m_picture.captureTime != 0)
    {
        LARGE_INTEGER now{};
        LARGE_INTEGER frequency{};
        QueryPerformanceCounter(&now);
        QueryPerformanceFrequency(&frequency);
        // The capture time can be any number, so whole numbers could overflow
        const double ticks = static_cast<double>(now.QuadPart) - static_cast<double>(m_picture.captureTime);
        m_statistics.totalDelay += 1000 * ticks / static_cast<double>(frequency.QuadPart);
    }
}

void SamplePump::Fill(IMFSample* sample, const Picture& picture)
{
    wil::com_ptr<IMFMediaBuffer> buffer;
    THROW_IF_FAILED(sample->GetBufferByIndex(0, &buffer));
    const auto surface = buffer.query<IMF2DBuffer2>();

    BYTE* pixels = nullptr;
    LONG pitch = 0;
    BYTE* start = nullptr;
    DWORD length = 0;
    THROW_IF_FAILED(surface->Lock2DSize(MF2DBuffer_LockFlags_Write, &pixels, &pitch, &start, &length));
    const auto unlock = wil::scope_exit([&] { surface->Unlock2D(); });

    const LONGLONG rows = m_format.SampleSize() / m_format.Stride();
    THROW_HR_IF(E_UNEXPECTED, pitch < static_cast<LONG>(m_format.Stride()) || length < pitch * rows);
    m_converter.Convert(picture, pixels, pitch);
    // The allocator leaves this at 0, which some programs take for an empty picture
    THROW_IF_FAILED(buffer->SetCurrentLength(m_format.SampleSize()));
}
