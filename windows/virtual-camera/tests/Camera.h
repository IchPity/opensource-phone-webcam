#pragma once

#include "../src/Formats.h"

// Class ID of the camera
constexpr GUID CameraClass{ 0x124d9465, 0xcbc4, 0x4f96, { 0xb4, 0xb9, 0x20, 0x07, 0x8a, 0xfe, 0x19, 0xf4 } };

// Tells the camera the full name of the pipe of a test, see "Finding the session" in FRAME-PIPE.md
constexpr GUID PipeNameAttribute{ 0xa14cff87, 0x8f8b, 0x4fe2, { 0xae, 0x90, 0x88, 0x15, 0x8d, 0x5c, 0x55, 0xf5 } };

// Tells the camera which program uses it, see MF_FRAMESERVER_CLIENTCONTEXT_CLIENTPID there
constexpr GUID ClientProcessAttribute{ 0x5f8d322e, 0x0fe4, 0x43e4, { 0x9e, 0x50, 0xd8, 0x3e, 0xcd, 0x9f, 0xc2, 0xb8 } };

// Everything the camera has to offer, in this order
extern const std::vector<Format> ExpectedFormats;

std::string NameOf(const Format& format);

// The camera DLL, loaded directly instead of by the camera service of Windows
class CameraLibrary
{
public:
    CameraLibrary();

    HRESULT GetClassObject(REFCLSID classId, REFIID iid, void** object) const;
    HRESULT CanUnloadNow() const;

private:
    wil::unique_hmodule m_module;
    decltype(&DllGetClassObject) m_getClassObject;
    decltype(&DllCanUnloadNow) m_canUnloadNow;
};

// The one that is loaded for the current test
const CameraLibrary& Library();
void LoadLibraryForTest();

// Fails if the test has left anything behind that still uses the DLL
void UnloadLibraryAfterTest();

wil::com_ptr<IMFActivate> CreateActivator(const std::wstring& pipe);

// One frame as a program gets it
struct Frame
{
    std::vector<BYTE> pixels; // Without gaps between the rows
    LONGLONG time = 0;        // In units of 100 nanoseconds
    LONGLONG duration = 0;
    double arrival = 0;       // Like Now()
    double age = 0;           // Milliseconds from its time stamp to its arrival

    // The luma value in the middle of the picture
    BYTE Brightness(const Format& format) const;
};

Frame CopyFrame(IMFSample* sample, const Format& format);

// A program that uses the camera through the source reader of Media Foundation, as most programs do
class Viewer
{
public:
    explicit Viewer(const std::wstring& pipe, const Format& format = ExpectedFormats.front());
    explicit Viewer(IMFActivate* activator, const Format& format = ExpectedFormats.front());

    void SetFormat(const Format& format);

    // Waits for the next frame
    Frame Read();

    // Reads until the condition is true for a frame, and returns that one
    Frame ReadUntil(const std::function<bool(const Frame&)>& condition, double limit = 3000);

    const Format& CurrentFormat() const;
    IMFSourceReader* Reader() const;

private:
    wil::com_ptr<IMFSourceReader> m_reader;
    Format m_format{};
};
