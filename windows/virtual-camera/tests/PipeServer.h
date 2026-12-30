#pragma once

#include "../src/FrameProtocol.h"
#include "../src/Picture.h"

// The conversation with one client. All methods throw when the client is gone or the server has to stop.
class Connection
{
public:
    Connection(HANDLE pipe, HANDLE stop);

    void Write(const void* data, size_t size);
    void Read(void* data, size_t size);
    FrameRequest ReadRequest();
    void Wait(DWORD milliseconds);

    // Reads until the client closes the pipe
    void WaitForClose();

    // Does something with the identity of the client, as far as the client allows that
    void RunAsClient(const std::function<void()>& action);

private:
    DWORD Finish(BOOL started, OVERLAPPED& transfer);

    HANDLE m_pipe;
    HANDLE m_stop;
    wil::unique_event m_transferred{ wil::EventOptions::ManualReset };
};

// Plays the other end of the frame pipe, right or wrong. The destructor closes all connections.
class PipeServer
{
public:
    // Runs on a thread of its own for each client. The connection ends when it returns.
    using Talk = std::function<void(Connection&)>;

    explicit PipeServer(Talk talk, std::wstring name = UniqueName());
    ~PipeServer();

    static std::wstring UniqueName();

    const std::wstring& Name() const;
    int ConnectionCount() const;

private:
    wil::unique_hfile CreateInstance(bool isFirst) const;
    void Accept();
    void Serve(wil::unique_hfile pipe);

    struct Client
    {
        std::atomic<bool> isGone = false;
        std::jthread thread;
    };

    const std::wstring m_name;
    const Talk m_talk;
    std::atomic<int> m_connectionCount = 0;
    wil::unique_event m_stop{ wil::EventOptions::ManualReset };
    wil::unique_hfile m_next;
    std::list<Client> m_clients; // Only used by m_acceptor until that has ended
    std::thread m_acceptor;
};

// Behaves exactly like the Windows app has to according to FRAME-PIPE.md
class FakeApp
{
public:
    explicit FakeApp(std::wstring name = PipeServer::UniqueName());
    ~FakeApp();

    const std::wstring& Name() const;
    int ConnectionCount() const;

    // Offers the picture as the next frame
    void Show(std::shared_ptr<const Picture> picture);
    void ShowNothing();

    // Clients that have an open connection and say that a program uses the camera
    int ViewerCount() const;

    // The first request that breaks the rules, or nothing
    std::string Complaint() const;

private:
    void Talk(Connection& connection);

    mutable std::mutex m_lock;
    std::condition_variable m_changed;
    std::shared_ptr<const Picture> m_picture;
    UINT64 m_sequence = 0;
    int m_change = 0; // Counts the changes between showing something and nothing
    bool m_stop = false;
    int m_viewerCount = 0;
    std::string m_complaint;
    PipeServer m_server;
};

// The header with which the app sends this picture
FrameHeader HeaderFor(const Picture& picture, UINT64 sequence);
