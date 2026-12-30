#include "pch.h"
#include "FrameClient.h"
#include "FrameProtocol.h"
#include "Trace.h"

namespace
{
    // Full name of the pipe of a test. Any user can create a camera with this attribute, and the camera service would
    // open whatever it says. So it must lead neither to a file nor to the pictures of another user.
    constexpr GUID TestPipeAttribute{ 0xa14cff87, 0x8f8b, 0x4fe2, { 0xae, 0x90, 0x88, 0x15, 0x8d, 0x5c, 0x55, 0xf5 } };
    constexpr std::wstring_view TestPipePrefix = LR"(\\.\pipe\OpenSourcePhoneWebcam.Test.)";

    // MF_FRAMESERVER_CLIENTCONTEXT_CLIENTPID, which Windows sets but does not declare: the program that uses the camera
    constexpr GUID ClientProcessAttribute{
        0x5f8d322e, 0x0fe4, 0x43e4, { 0x9e, 0x50, 0xd8, 0x3e, 0xcd, 0x9f, 0xc2, 0xb8 } };

    // All times in milliseconds
    constexpr DWORD RetryDelay = 500;
    constexpr DWORD BusyDelay = 20;
    constexpr DWORD LongestWait = 1000;
    constexpr DWORD TransferTimeout = 1000;
    constexpr DWORD ShortestTurn = 5;

    // The camera service may not ask for the session of a program that belongs to a user, but it may list all programs
    std::optional<DWORD> FindSession(DWORD program)
    {
        wil::unique_wtsmem_ptr<WTS_PROCESS_INFOW> programs;
        DWORD count = 0;
        THROW_IF_WIN32_BOOL_FALSE(
            WTSEnumerateProcessesW(WTS_CURRENT_SERVER_HANDLE, 0, 1, wil::out_param(programs), &count));
        const std::span all(programs.get(), count);
        const auto found = std::ranges::find(all, program, &WTS_PROCESS_INFOW::ProcessId);
        return found == all.end() ? std::nullopt : std::optional(found->SessionId);
    }
}

PipeAddress FindPipe(IMFAttributes* attributes)
{
    wil::unique_cotaskmem_string text;
    UINT32 length = 0;
    if (SUCCEEDED(attributes->GetAllocatedString(TestPipeAttribute, &text, &length)))
    {
        const std::wstring_view name = text.get();
        if (name.starts_with(TestPipePrefix) &&
            name.find_first_of(LR"(\/)", TestPipePrefix.size()) == std::wstring_view::npos)
        {
            return { std::wstring(name), std::nullopt };
        }
    }

    // Only guess the session if Windows does not name the program. Otherwise one user could get the pictures of another.
    UINT32 program = 0;
    const bool isKnown = SUCCEEDED(attributes->GetUINT32(ClientProcessAttribute, &program));
    const std::optional<DWORD> session = isKnown ? FindSession(program) : WTSGetActiveConsoleSessionId();
    TRACE("FindPipe", TraceLoggingUInt32(program, "program"), TraceLoggingInt32(session ? *session : -1, "session"));
    return { session ? std::format(LR"(\\.\pipe\OpenSourcePhoneWebcam.Frames.v1.{})", *session) : L"", session };
}

FrameClient::FrameClient(PipeAddress address, Show show) :
    m_address(std::move(address)), m_show(std::move(show)), m_thread([this] { Run(); })
{
}

FrameClient::~FrameClient()
{
    m_stop.SetEvent();
    m_thread.join();
}

void FrameClient::Run() noexcept
{
    SetThreadDescription(GetCurrentThread(), L"Phone webcam: pipe");
    DWORD delay = 0;
    DWORD lastError = ERROR_SUCCESS;
    while (!m_stop.wait(delay))
    {
        const DWORD error = Connect();
        if (error != lastError)
        {
            TRACE("Connect", TraceLoggingWideString(m_address.name.c_str(), "pipe"), TraceLoggingWinError(error, "result"));
            lastError = error;
        }
        if (error == ERROR_PIPE_BUSY)
        {
            // The app is there and will accept the next client in a moment
            delay = BusyDelay;
            continue;
        }
        if (error == ERROR_SUCCESS)
        {
            const HRESULT reason = wil::ResultFromException([&] { THROW_IF_FAILED(Converse()); });
            TRACE("Disconnect", TraceLoggingHexInt32(reason, "reason"));
            m_pipe.reset();
        }
        m_show(nullptr);
        delay = RetryDelay;
    }
}

DWORD FrameClient::Connect()
{
    // Not GENERIC_WRITE: that would include the right to create another instance of the pipe, which the app does not
    // grant. The other flags prevent that the server can act on behalf of the camera service.
    m_pipe.reset(CreateFileW(m_address.name.c_str(), FILE_READ_DATA | FILE_WRITE_DATA, 0, nullptr, OPEN_EXISTING,
        FILE_FLAG_OVERLAPPED | SECURITY_SQOS_PRESENT | SECURITY_IDENTIFICATION, nullptr));
    if (!m_pipe)
    {
        return GetLastError();
    }

    // Any user can create a pipe with this name first. Only believe the one in the right session.
    ULONG session = 0;
    if (m_address.session &&
        (!GetNamedPipeServerSessionId(m_pipe.get(), &session) || session != *m_address.session))
    {
        m_pipe.reset();
        return ERROR_ACCESS_DENIED;
    }
    return ERROR_SUCCESS;
}

// Asks for one picture after the other until the pipe breaks, the app breaks the rules or the client has to stop
HRESULT FrameClient::Converse()
{
    Picture picture;
    FrameRequest request; // Does not wait the first time, to know at once whether there is a picture
    for (;;)
    {
        const auto start = std::chrono::steady_clock::now();

        ResetEvent(m_transferred.get());
        OVERLAPPED transfer{ .hEvent = m_transferred.get() };
        DWORD sent = 0;
        RETURN_IF_FAILED(FinishTransfer(
            WriteFile(m_pipe.get(), &request, sizeof(request), nullptr, &transfer), transfer, TransferTimeout, sent));

        FrameHeader header;
        RETURN_IF_FAILED(Read(&header, sizeof(header), request.longestWait + TransferTimeout));
        if (const char* violation = FindViolation(header, request.lastSequence))
        {
            TRACE("Violation", TraceLoggingString(violation, "wrong"));
            return HRESULT_FROM_WIN32(ERROR_INVALID_DATA);
        }

        if (header.status == FrameStatus::Frame)
        {
            picture.width = header.width;
            picture.height = header.height;
            picture.stride = header.stride;
            picture.matrix = static_cast<ColorMatrix>(header.matrix);
            picture.range = static_cast<ColorRange>(header.range);
            picture.captureTime = header.captureTime;
            picture.pixels.resize(header.pictureSize + Picture::Padding);
            RETURN_IF_FAILED(Read(picture.pixels.data(), header.pictureSize, TransferTimeout));
            m_show(&picture);
            request.lastSequence = header.sequence;
        }
        else if (header.status == FrameStatus::NoPicture)
        {
            m_show(nullptr);
        }
        request.longestWait = LongestWait;

        // An app that never waits must not keep the camera service busy
        const auto turn = std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::steady_clock::now() - start);
        if (turn.count() < ShortestTurn && m_stop.wait(ShortestTurn))
        {
            return HRESULT_FROM_WIN32(ERROR_OPERATION_ABORTED);
        }
    }
}

HRESULT FrameClient::Read(void* data, DWORD size, DWORD timeout)
{
    const ULONGLONG deadline = GetTickCount64() + timeout;
    auto target = static_cast<BYTE*>(data);
    while (size > 0)
    {
        const ULONGLONG now = GetTickCount64();
        RETURN_HR_IF(HRESULT_FROM_WIN32(ERROR_TIMEOUT), now > deadline);

        ResetEvent(m_transferred.get());
        OVERLAPPED transfer{ .hEvent = m_transferred.get() };
        DWORD received = 0;
        RETURN_IF_FAILED(FinishTransfer(ReadFile(m_pipe.get(), target, size, nullptr, &transfer), transfer,
            static_cast<DWORD>(deadline - now), received));
        RETURN_HR_IF(HRESULT_FROM_WIN32(ERROR_BROKEN_PIPE), received == 0);
        target += received;
        size -= received;
    }
    return S_OK;
}

HRESULT FrameClient::FinishTransfer(BOOL started, OVERLAPPED& transfer, DWORD timeout, DWORD& transferred)
{
    if (!started && GetLastError() != ERROR_IO_PENDING)
    {
        return HRESULT_FROM_WIN32(GetLastError());
    }

    const HANDLE events[] = { m_stop.get(), m_transferred.get() };
    const DWORD result = WaitForMultipleObjects(ARRAYSIZE(events), events, FALSE, timeout);
    if (result != WAIT_OBJECT_0 + 1)
    {
        CancelIoEx(m_pipe.get(), &transfer);
    }

    // Also wait for a canceled transfer to end, because Windows uses the buffer until then
    if (!GetOverlappedResult(m_pipe.get(), &transfer, &transferred, TRUE))
    {
        return result == WAIT_TIMEOUT ? HRESULT_FROM_WIN32(ERROR_TIMEOUT) : HRESULT_FROM_WIN32(GetLastError());
    }
    return S_OK;
}
