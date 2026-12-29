#include "pch.h"
#include "Trace.h"

// {d53ccc38-6af3-5047-2683-d1b19f4eb779}, which Windows tools derive from the name
TRACELOGGING_DEFINE_PROVIDER(TraceProvider, "OpenSourcePhoneWebcam.VirtualCamera",
    (0xd53ccc38, 0x6af3, 0x5047, 0x26, 0x83, 0xd1, 0xb1, 0x9f, 0x4e, 0xb7, 0x79));

void StartTracing()
{
    TraceLoggingRegister(TraceProvider);

    // Everything that the macros of WIL (RETURN_IF_FAILED and so on) report
    wil::SetResultLoggingCallback([](const wil::FailureInfo& failure) noexcept {
        wchar_t text[1024];
        if (SUCCEEDED(wil::GetFailureLogString(text, ARRAYSIZE(text), failure)))
        {
            TRACE("Failure", TraceLoggingWideString(text, "text"));
        }
    });
}

void StopTracing()
{
    TraceLoggingUnregister(TraceProvider);
}
