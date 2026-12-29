#pragma once

#include "Converter.h"
#include "Formats.h"
#include "FrameClient.h"

// Answers the sample requests of a running stream: a new picture at once, otherwise the last one again or the
// placeholder, never faster than the frame rate. Works on threads of its own from construction to destruction.
class SamplePump
{
public:
    SamplePump(const Format& format, wil::com_ptr<IMFVideoSampleAllocator> allocator,
        wil::com_ptr<IMFMediaEventQueue> events, PipeAddress pipe);
    ~SamplePump();

    // The token may be null. It comes back with the sample, so that the program can tell its requests apart.
    void Request(IUnknown* token);

private:
    enum class Content
    {
        Unknown, // The app has not answered yet
        Placeholder,
        Phone,
    };

    void Show(Picture* picture);
    void Run() noexcept;
    bool WaitUntilDue();
    LONGLONG DueTime() const;
    void AnswerRequest();
    void Fill(IMFSample* sample, const Picture& picture);

    const Format m_format;
    const wil::com_ptr<IMFVideoSampleAllocator> m_allocator;
    const wil::com_ptr<IMFMediaEventQueue> m_events;
    const LONGLONG m_start; // Times are in the unit of MFGetSystemTime, 100 nanoseconds
    const LONGLONG m_tolerance;

    std::mutex m_lock; // Protects this group
    std::deque<wil::com_ptr<IUnknown>> m_requests;
    Content m_content = Content::Unknown;
    Picture m_next;
    bool m_isNew = false; // m_next has not been sent yet
    bool m_stop = false;

    // Only m_thread uses this group
    LONGLONG m_earliest; // When the next sample may be sent
    LONGLONG m_lastNew = 0;
    Picture m_picture;
    Picture m_placeholder;
    Converter m_converter;

    wil::unique_event m_wake{ wil::EventOptions::None };
    wil::unique_handle m_timer;
    FrameClient m_client;
    std::thread m_thread;
};
