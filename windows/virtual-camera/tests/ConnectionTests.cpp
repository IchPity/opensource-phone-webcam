#include "pch.h"
#include "Camera.h"
#include "Pictures.h"
#include "PipeServer.h"
#include "Test.h"
#include "TestVectors.h"

namespace
{
    // An activation object like the one in the camera service: it does not know a pipe, but the program that uses it
    wil::com_ptr<IMFActivate> CreateActivatorFor(DWORD program)
    {
        const auto activator = CreateActivator(L"");
        THROW_IF_FAILED(activator->DeleteItem(PipeNameAttribute));
        THROW_IF_FAILED(activator->SetUINT32(ClientProcessAttribute, program));
        return activator;
    }

    DWORD SessionOf(DWORD program)
    {
        DWORD session = 0;
        THROW_IF_WIN32_BOOL_FALSE(ProcessIdToSessionId(program, &session));
        return session;
    }

    // Windows itself, which always runs in session 0, where no user is
    constexpr DWORD SystemProcess = 4;

    // Plays the Windows app of a session, under its real name. Returns nothing if the name is taken.
    std::unique_ptr<FakeApp> StartAppOf(DWORD session)
    {
        try
        {
            return std::make_unique<FakeApp>(std::format(LR"(\\.\pipe\OpenSourcePhoneWebcam.Frames.v1.{})", session));
        }
        catch (const wil::ResultException& error)
        {
            THROW_HR_IF(error.GetErrorCode(), error.GetErrorCode() != HRESULT_FROM_WIN32(ERROR_ACCESS_DENIED));
            Note("not tested, because the Windows app is running");
            return nullptr;
        }
    }

    bool IsPlaceholder(const Frame& frame)
    {
        return frame.pixels[0] >= 20 && frame.pixels[0] <= 32; // Its background
    }
}

TEST(connection, SendsTheRequestsOfTheProtocol)
{
    std::array<BYTE, sizeof(FrameRequest)> first{};
    std::array<BYTE, sizeof(FrameRequest)> second{};
    std::atomic<bool> done = false;
    PipeServer server([&](Connection& connection) {
        connection.Read(first.data(), first.size());
        const FrameHeader nothing{ .magic = 0x53465750, .version = 1, .size = 64, .status = FrameStatus::NoPicture };
        connection.Write(&nothing, sizeof(nothing));
        connection.Read(second.data(), second.size());
        done = true;
        connection.WaitForClose();
    });
    Viewer viewer(server.Name());
    viewer.Read();
    WAIT_FOR(done.load(), 2000);

    // The first request asks whether there is a picture right now, all others wait for the next one
    const std::vector<BYTE> expected = ReadTestVectors(L"requests")[0].bytes;
    CHECK(std::ranges::equal(second, expected));
    std::fill_n(second.begin() + 16, 4, BYTE{ 0 });
    CHECK(first == second);
}

TEST(connection, DoesNotLetTheAppActForTheCameraService)
{
    std::atomic<int> level = -1;
    PipeServer server([&](Connection& connection) {
        connection.ReadRequest();
        connection.RunAsClient([&] {
            wil::unique_handle token;
            THROW_IF_WIN32_BOOL_FALSE(OpenThreadToken(GetCurrentThread(), TOKEN_QUERY, TRUE, &token));
            SECURITY_IMPERSONATION_LEVEL allowed{};
            DWORD size = 0;
            THROW_IF_WIN32_BOOL_FALSE(
                GetTokenInformation(token.get(), TokenImpersonationLevel, &allowed, sizeof(allowed), &size));
            level = allowed;
        });
        connection.WaitForClose();
    });
    Viewer viewer(server.Name());
    viewer.Read();
    WAIT_FOR(level.load() != -1, 2000);
    CHECK_EQUAL(int{ SecurityIdentification }, level.load());
}

TEST(connection, FindsAnAppThatStartsLater)
{
    const std::wstring name = PipeServer::UniqueName();
    Viewer viewer(name);
    viewer.Read();
    for (int i = 0; i < 3; ++i)
    {
        FakeApp app(name);
        app.Show(PlainPicture(1280, 720, 200));
        const double start = Now();
        viewer.ReadUntil([&](const Frame& frame) { return frame.Brightness(viewer.CurrentFormat()) == 200; });
        CHECK_BETWEEN(0, Now() - start, 650); // It tries every 500 ms
        CHECK_EQUAL(1, app.ConnectionCount());
    }
}

TEST(connection, ShowsThePlaceholderWhenTheAppEnds)
{
    Viewer viewer(PipeServer::UniqueName());
    const std::vector<BYTE> placeholder = viewer.Read().pixels;

    auto app = std::make_unique<FakeApp>();
    Viewer other(app->Name());
    app->Show(PlainPicture(1280, 720, 200));
    other.ReadUntil([&](const Frame& frame) { return frame.Brightness(other.CurrentFormat()) == 200; });
    app.reset();
    const double start = Now();
    other.ReadUntil([&](const Frame& frame) { return frame.pixels == placeholder; });
    CHECK_BETWEEN(0, Now() - start, 150);
}

TEST(connection, EndsWhenNoProgramUsesTheCamera)
{
    FakeApp app;
    app.Show(PlainPicture(1280, 720, 200));
    {
        Viewer viewer(app.Name());
        viewer.Read();
        CHECK_EQUAL(1, app.ViewerCount());
    }
    WAIT_FOR(app.ViewerCount() == 0, 1500); // The app looks after its waiting time of at most a second
    CHECK_EQUAL(std::string(), app.Complaint());
}

// Without a name in the attributes, the pipe of the session counts in which the program runs that uses the camera
TEST(connection, FindsThePipeOfTheSession)
{
    if (const auto app = StartAppOf(SessionOf(GetCurrentProcessId())))
    {
        app->Show(PlainPicture(1280, 720, 200));
        Viewer viewer(CreateActivatorFor(GetCurrentProcessId()).get());
        CHECK_EQUAL(200, viewer.Read().Brightness(viewer.CurrentFormat()));
    }
}

// Several users can be logged in on the same PC, and each one only sees the own phone
TEST(connection, ShowsNoPicturesToOtherSessions)
{
    constexpr DWORD EndedProcess = 0xFFFFFFF0; // No process has a number like that
    if (const auto app = StartAppOf(SessionOf(GetCurrentProcessId())))
    {
        app->Show(PlainPicture(1280, 720, 200));
        for (const DWORD program : { SystemProcess, EndedProcess })
        {
            Viewer viewer(CreateActivatorFor(program).get());
            CHECK(IsPlaceholder(viewer.Read()));
            CHECK_EQUAL(0, app->ConnectionCount());
        }
    }
}

// Any user can create a pipe with the name of another session and wait for the camera there
TEST(connection, IgnoresAnImpostorFromAnotherSession)
{
    if (const auto impostor = StartAppOf(0))
    {
        impostor->Show(PlainPicture(1280, 720, 200));
        Viewer viewer(CreateActivatorFor(SystemProcess).get());
        CHECK(IsPlaceholder(viewer.Read()));
        WAIT_FOR(impostor->ConnectionCount() >= 2, 2000);
        CHECK(IsPlaceholder(viewer.Read()));
    }
}

// Any user can create a camera with any attributes. The camera service must not touch anything for him.
TEST(connection, OpensNothingButTestPipesByName)
{
    const std::filesystem::path file =
        std::filesystem::temp_directory_path() / std::format("PhoneWebcam.Test.{}.txt", GetCurrentProcessId());
    const auto remove = wil::scope_exit([&] { std::filesystem::remove(file); });
    const std::string content(100, 'x');
    std::ofstream(file) << content;

    const std::wstring path = file.wstring();
    for (const std::wstring& name : { path, LR"(\\.\)" + path, LR"(\\.\pipe\..\)" + path,
             LR"(\\.\pipe\OpenSourcePhoneWebcam.Test.\..\..\)" + path,
             LR"(\\.\pipe\OpenSourcePhoneWebcam.Test./../../)" + path })
    {
        Viewer viewer(name);
        viewer.Read();
        std::string now;
        std::ifstream(file) >> now;
        CHECK_EQUAL(content, now);
    }

    // The pictures of another user, who may be logged in at the same time
    if (const auto app = StartAppOf(99))
    {
        app->Show(PlainPicture(1280, 720, 200));
        Viewer viewer(app->Name());
        CHECK(viewer.Read().Brightness(viewer.CurrentFormat()) != 200);
        CHECK_EQUAL(0, app->ConnectionCount());
    }
}

TEST(connection, ServesSeveralProgramsAtOnce)
{
    FakeApp app;
    app.Show(PlainPicture(1280, 720, 200));
    std::vector<std::unique_ptr<Viewer>> viewers;
    for (const Format& format : ExpectedFormats)
    {
        viewers.push_back(std::make_unique<Viewer>(app.Name(), format));
        CHECK_EQUAL(200, viewers.back()->Read().Brightness(format));
    }
    CHECK_EQUAL(static_cast<int>(viewers.size()), app.ViewerCount());

    // When some of them end, the others go on
    viewers.erase(viewers.begin(), viewers.begin() + viewers.size() / 2);
    app.Show(PlainPicture(1280, 720, 100));
    for (const auto& viewer : viewers)
    {
        viewer->ReadUntil([&](const Frame& frame) { return frame.Brightness(viewer->CurrentFormat()) == 100; });
    }
    CHECK_EQUAL(std::string(), app.Complaint());
}
