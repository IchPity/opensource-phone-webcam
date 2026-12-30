#include "pch.h"
#include "PipeServer.h"

Connection::Connection(HANDLE pipe, HANDLE stop) : m_pipe(pipe), m_stop(stop)
{
}

void Connection::Write(const void* data, size_t size)
{
    auto source = static_cast<const BYTE*>(data);
    while (size > 0)
    {
        ResetEvent(m_transferred.get());
        OVERLAPPED transfer{ .hEvent = m_transferred.get() };
        const DWORD sent =
            Finish(WriteFile(m_pipe, source, static_cast<DWORD>(size), nullptr, &transfer), transfer);
        source += sent;
        size -= sent;
    }
}

void Connection::Read(void* data, size_t size)
{
    auto target = static_cast<BYTE*>(data);
    while (size > 0)
    {
        ResetEvent(m_transferred.get());
        OVERLAPPED transfer{ .hEvent = m_transferred.get() };
        const DWORD received =
            Finish(ReadFile(m_pipe, target, static_cast<DWORD>(size), nullptr, &transfer), transfer);
        target += received;
        size -= received;
    }
}

FrameRequest Connection::ReadRequest()
{
    FrameRequest request;
    Read(&request, sizeof(request));
    return request;
}

void Connection::Wait(DWORD milliseconds)
{
    THROW_HR_IF(E_ABORT, WaitForSingleObject(m_stop, milliseconds) == WAIT_OBJECT_0);
}

void Connection::WaitForClose()
{
    BYTE ignored;
    for (;;)
    {
        Read(&ignored, 1);
    }
}

void Connection::RunAsClient(const std::function<void()>& action)
{
    THROW_IF_WIN32_BOOL_FALSE(ImpersonateNamedPipeClient(m_pipe));
    const auto revert = wil::scope_exit([] { RevertToSelf(); });
    action();
}

DWORD Connection::Finish(BOOL started, OVERLAPPED& transfer)
{
    THROW_LAST_ERROR_IF(!started && GetLastError() != ERROR_IO_PENDING);
    const HANDLE events[] = { m_stop, m_transferred.get() };
    if (WaitForMultipleObjects(ARRAYSIZE(events), events, FALSE, INFINITE) == WAIT_OBJECT_0)
    {
        CancelIoEx(m_pipe, &transfer);
    }
    DWORD transferred = 0;
    THROW_IF_WIN32_BOOL_FALSE(GetOverlappedResult(m_pipe, &transfer, &transferred, TRUE));
    return transferred;
}

PipeServer::PipeServer(Talk talk, std::wstring name) :
    m_name(std::move(name)), m_talk(std::move(talk)), m_next(CreateInstance(true)), m_acceptor([this] { Accept(); })
{
}

PipeServer::~PipeServer()
{
    m_stop.SetEvent();
    m_acceptor.join();
}

std::wstring PipeServer::UniqueName()
{
    static std::atomic<int> count = 0;
    return std::format(LR"(\\.\pipe\OpenSourcePhoneWebcam.Test.{}.{})", GetCurrentProcessId(), ++count);
}

const std::wstring& PipeServer::Name() const
{
    return m_name;
}

int PipeServer::ConnectionCount() const
{
    return m_connectionCount;
}

wil::unique_hfile PipeServer::CreateInstance(bool isFirst) const
{
    // Like the app: this user may do everything, the accounts of the camera services may only read and write
    wil::unique_hlocal_security_descriptor access;
    THROW_IF_WIN32_BOOL_FALSE(ConvertStringSecurityDescriptorToSecurityDescriptorW(
        L"D:P(A;;GA;;;OW)(A;;0x12019b;;;LS)(A;;0x12019b;;;SY)", SDDL_REVISION_1, &access, nullptr));
    SECURITY_ATTRIBUTES attributes{ .nLength = sizeof(attributes), .lpSecurityDescriptor = access.get() };

    wil::unique_hfile pipe(CreateNamedPipeW(m_name.c_str(),
        PIPE_ACCESS_DUPLEX | FILE_FLAG_OVERLAPPED | (isFirst ? FILE_FLAG_FIRST_PIPE_INSTANCE : 0),
        PIPE_TYPE_BYTE | PIPE_REJECT_REMOTE_CLIENTS, PIPE_UNLIMITED_INSTANCES, 65536, 4096, 0, &attributes));
    THROW_LAST_ERROR_IF(!pipe);
    return pipe;
}

void PipeServer::Accept()
{
    wil::unique_event connected(wil::EventOptions::ManualReset);
    for (;;)
    {
        ResetEvent(connected.get());
        OVERLAPPED transfer{ .hEvent = connected.get() };
        const BOOL done = ConnectNamedPipe(m_next.get(), &transfer);
        if (!done && GetLastError() == ERROR_IO_PENDING)
        {
            const HANDLE events[] = { m_stop.get(), connected.get() };
            if (WaitForMultipleObjects(ARRAYSIZE(events), events, FALSE, INFINITE) == WAIT_OBJECT_0)
            {
                CancelIoEx(m_next.get(), &transfer);
                DWORD ignored = 0;
                GetOverlappedResult(m_next.get(), &transfer, &ignored, TRUE);
                return;
            }
        }
        if (m_stop.is_signaled())
        {
            return;
        }

        ++m_connectionCount;
        std::erase_if(m_clients, [](const Client& client) { return client.isGone.load(); });
        Client& client = m_clients.emplace_back();
        client.thread = std::jthread([this, &client, pipe = std::move(m_next)]() mutable {
            Serve(std::move(pipe));
            client.isGone = true;
        });
        m_next = CreateInstance(false);
    }
}

void PipeServer::Serve(wil::unique_hfile pipe)
{
    try
    {
        Connection connection(pipe.get(), m_stop.get());
        m_talk(connection);
        FlushFileBuffers(pipe.get());
    }
    catch (const wil::ResultException&)
    {
        // The client has closed the pipe or the test is over
    }
}

FakeApp::FakeApp(std::wstring name) : m_server([this](Connection& connection) { Talk(connection); }, std::move(name))
{
}

FakeApp::~FakeApp()
{
    {
        const std::scoped_lock lock(m_lock);
        m_stop = true;
    }
    m_changed.notify_all();
}

const std::wstring& FakeApp::Name() const
{
    return m_server.Name();
}

int FakeApp::ConnectionCount() const
{
    return m_server.ConnectionCount();
}

void FakeApp::Show(std::shared_ptr<const Picture> picture)
{
    {
        const std::scoped_lock lock(m_lock);
        m_change += m_picture ? 0 : 1;
        m_picture = std::move(picture);
        ++m_sequence;
    }
    m_changed.notify_all();
}

void FakeApp::ShowNothing()
{
    {
        const std::scoped_lock lock(m_lock);
        m_change += m_picture ? 1 : 0;
        m_picture = nullptr;
    }
    m_changed.notify_all();
}

int FakeApp::ViewerCount() const
{
    const std::scoped_lock lock(m_lock);
    return m_viewerCount;
}

std::string FakeApp::Complaint() const
{
    const std::scoped_lock lock(m_lock);
    return m_complaint;
}

void FakeApp::Talk(Connection& connection)
{
    {
        const std::scoped_lock lock(m_lock);
        ++m_viewerCount;
    }
    const auto leave = wil::scope_exit([&] {
        const std::scoped_lock lock(m_lock);
        --m_viewerCount;
    });

    UINT64 lastSequence = 0;
    int lastChange = -1;
    for (;;)
    {
        const FrameRequest request = connection.ReadRequest();
        FrameHeader header{ .magic = 0x53465750, .version = 1, .size = 64 };
        std::shared_ptr<const Picture> picture;
        {
            std::unique_lock lock(m_lock);
            const FrameRequest right;
            if (request.magic != right.magic || request.version != right.version || request.size != right.size ||
                request.flags != 1 || request.longestWait > 1000 || request.lastSequence != lastSequence)
            {
                m_complaint = std::format("magic {:08X}, version {}, size {}, last {}, wait {}, flags {:X}",
                    request.magic, request.version, request.size, request.lastSequence, request.longestWait,
                    request.flags);
            }

            const auto hasNews = [&] {
                return m_stop || (m_picture ? m_sequence > request.lastSequence : m_change != lastChange);
            };
            m_changed.wait_for(lock, std::chrono::milliseconds(request.longestWait), hasNews);
            THROW_HR_IF(E_ABORT, m_stop);
            lastChange = m_change;
            if (!m_picture)
            {
                header.status = FrameStatus::NoPicture;
            }
            else if (m_sequence > request.lastSequence)
            {
                picture = m_picture;
                header = HeaderFor(*picture, m_sequence);
                lastSequence = m_sequence;
            }
            else
            {
                header.status = FrameStatus::NoNewerFrame;
            }
        }
        connection.Write(&header, sizeof(header));
        if (picture)
        {
            connection.Write(picture->pixels.data(), header.pictureSize);
        }
    }
}

FrameHeader HeaderFor(const Picture& picture, UINT64 sequence)
{
    return {
        .magic = 0x53465750,
        .version = 1,
        .size = 64,
        .status = FrameStatus::Frame,
        .pictureSize = picture.stride * picture.height * 3 / 2,
        .sequence = sequence,
        .captureTime = picture.captureTime,
        .format = 1,
        .width = picture.width,
        .height = picture.height,
        .stride = picture.stride,
        .matrix = static_cast<UINT32>(picture.matrix),
        .range = static_cast<UINT32>(picture.range),
    };
}
