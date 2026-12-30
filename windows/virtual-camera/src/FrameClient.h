#pragma once

#include "Picture.h"

// Where the Windows app serves its pictures
struct PipeAddress
{
    std::wstring name;            // Empty if there cannot be an app
    std::optional<DWORD> session; // Session in which the server has to run, if that matters
};

// Finds the app in the session of the program that uses the camera, see "Finding the session" in FRAME-PIPE.md
PipeAddress FindPipe(IMFAttributes* attributes);

// Fetches pictures from the Windows app on a thread of its own, from construction to destruction
class FrameClient
{
public:
    // Called with every new picture, whose content may be swapped out, and with nullptr if there is none
    using Show = std::function<void(Picture*)>;

    FrameClient(PipeAddress address, Show show);
    ~FrameClient();

private:
    void Run() noexcept;
    DWORD Connect();
    HRESULT Converse();
    HRESULT Read(void* data, DWORD size, DWORD timeout);
    HRESULT FinishTransfer(BOOL started, OVERLAPPED& transfer, DWORD timeout, DWORD& transferred);

    const PipeAddress m_address;
    const Show m_show;
    wil::unique_event m_stop{ wil::EventOptions::ManualReset };
    wil::unique_event m_transferred{ wil::EventOptions::ManualReset };
    wil::unique_hfile m_pipe;
    std::thread m_thread;
};
