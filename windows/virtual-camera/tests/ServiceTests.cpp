#include "pch.h"
#include "Camera.h"
#include "Movie.h"
#include "Pictures.h"
#include "PipeServer.h"
#include "Reference.h"
#include "RegisteredCamera.h"
#include "Test.h"

// The whole way that a picture takes later: through the pipe into the camera service of Windows, which loads the DLL,
// and from there into a program. Needs the registered DLL, see test-camera-service.ps1.

namespace
{
    // The process in which Windows runs our code
    struct ServiceProcess
    {
        DWORD id = 0;
        DWORD handles = 0;
        double megabytes = 0;
    };

    ServiceProcess FindCameraService()
    {
        const wil::unique_schandle manager(OpenSCManagerW(nullptr, nullptr, SC_MANAGER_CONNECT));
        THROW_LAST_ERROR_IF(!manager);
        const wil::unique_schandle service(OpenServiceW(manager.get(), L"FrameServer", SERVICE_QUERY_STATUS));
        THROW_LAST_ERROR_IF(!service);
        SERVICE_STATUS_PROCESS status{};
        DWORD needed = 0;
        THROW_IF_WIN32_BOOL_FALSE(QueryServiceStatusEx(
            service.get(), SC_STATUS_PROCESS_INFO, reinterpret_cast<BYTE*>(&status), sizeof(status), &needed));

        ServiceProcess result{ .id = status.dwProcessId };
        const wil::unique_handle process(OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, result.id));
        THROW_LAST_ERROR_IF(!process);
        THROW_IF_WIN32_BOOL_FALSE(GetProcessHandleCount(process.get(), &result.handles));
        PROCESS_MEMORY_COUNTERS_EX memory{};
        THROW_IF_WIN32_BOOL_FALSE(
            GetProcessMemoryInfo(process.get(), reinterpret_cast<PROCESS_MEMORY_COUNTERS*>(&memory), sizeof(memory)));
        result.megabytes = memory.PrivateUsage / 1024.0 / 1024.0;
        return result;
    }
}

TEST(service, ShowsThePlaceholderWithoutTheApp)
{
    const RegisteredCamera camera;
    Viewer direct(PipeServer::UniqueName());
    Viewer viewer(camera.Find().get());
    for (const Format& format : ExpectedFormats)
    {
        viewer.SetFormat(format);
        direct.SetFormat(format);
        CHECK(viewer.Read().pixels == direct.Read().pixels);
    }
}

TEST(service, DeliversThePicturesOfTheApp)
{
    const RegisteredCamera camera;
    FakeApp app(SessionPipe());
    const auto picture = NoisePicture(1920, 1080, 1, 2048);
    app.Show(picture);
    Viewer viewer(camera.Find().get());
    for (const Format& format : ExpectedFormats)
    {
        viewer.SetFormat(format);
        const auto expected = ConvertSlowly(*picture, format);
        viewer.ReadUntil([&](const Frame& frame) {
            return std::ranges::equal(expected, frame.pixels, [](int a, int b) { return std::abs(a - b) <= 2; });
        });
    }
    CHECK_EQUAL(std::string(), app.Complaint());
}

TEST(service, KeepsTheRateAndDeliversAtOnce)
{
    const RegisteredCamera camera;
    FakeApp app(SessionPipe());
    Viewer viewer(camera.Find().get());
    for (const Format& format : { Format{ MFVideoFormat_NV12, 1280, 720, 30 }, Format{ MFVideoFormat_NV12, 1920, 1080, 60 } })
    {
        viewer.SetFormat(format);
        const Movie movie(app, [&] { return 1000.0 / format.rate; });
        viewer.ReadUntil([&](const Frame& frame) { return frame.Brightness(format) >= Movie::Darkest; });
        std::vector<double> delays;
        LONGLONG lastTime = 0;
        double start = 0;
        while (delays.size() < 3 * format.rate)
        {
            const Frame frame = viewer.Read();
            CHECK(frame.time > lastTime);
            lastTime = frame.time;
            start = delays.empty() ? frame.arrival : start;
            delays.push_back(frame.arrival - movie.TimeOf(frame.Brightness(format)));
        }
        const double rate = 1000 * (delays.size() - 1) / (Now() - start);
        std::ranges::sort(delays);
        Note(std::format("{}: {:.1f} fps, from the app to the program in {:.1f} ms, 90 % in at most {:.1f} ms", NameOf(format), rate,
            delays[delays.size() / 2], delays[delays.size() * 9 / 10]));
        CHECK_BETWEEN(format.rate * 0.9, rate, format.rate * 1.05);
        CHECK_BETWEEN(0, delays[delays.size() / 2], 50);
    }
}

// While a program does not read, the camera service may collect frames for it. Their time stamps still have to tell when
// the camera handed them out.
TEST(service, KeepsTheTimeOfEveryPicture)
{
    const RegisteredCamera camera;
    FakeApp app(SessionPipe());
    Viewer viewer(camera.Find().get());
    const Format& format = viewer.CurrentFormat();
    const Movie movie(app, [] { return 1000.0 / 30; });
    viewer.ReadUntil([&](const Frame& frame) { return frame.Brightness(format) >= Movie::Darkest; });
    SleepUntil(Now() + 600);

    int late = 0;
    for (int i = 0; i < 60; ++i)
    {
        const Frame frame = viewer.Read();
        late += frame.age > 50;
        CHECK_BETWEEN(0, frame.arrival - frame.age - movie.TimeOf(frame.Brightness(format)), 100);
        CHECK(i < 30 || frame.age < 50); // After a second, the program has caught up
    }
    Note(std::format("{} frames had been waiting", late));
}

TEST(service, FollowsTheApp)
{
    const RegisteredCamera camera;
    Viewer direct(PipeServer::UniqueName());
    const std::vector<BYTE> placeholder = direct.Read().pixels;
    Viewer viewer(camera.Find().get());
    for (int i = 0; i < 3; ++i)
    {
        viewer.ReadUntil([&](const Frame& frame) { return frame.pixels == placeholder; });
        FakeApp app(SessionPipe());
        app.Show(PlainPicture(1280, 720, 200));
        viewer.ReadUntil([&](const Frame& frame) { return frame.Brightness(viewer.CurrentFormat()) == 200; });
        app.ShowNothing();
        viewer.ReadUntil([&](const Frame& frame) { return frame.pixels == placeholder; });
        app.Show(PlainPicture(1280, 720, 100));
        viewer.ReadUntil([&](const Frame& frame) { return frame.Brightness(viewer.CurrentFormat()) == 100; });
    }
}

// The app answers nothing, too slowly, only half or wrongly. Programs get the placeholder in the meantime, and as soon as
// a proper app is there, its pictures.
TEST(service, SurvivesAnAppThatMisbehaves)
{
    const auto picture = PlainPicture(1280, 720, 200);
    const FrameHeader header = HeaderFor(*picture, 1);
    const size_t half = header.pictureSize / 2;
    FrameHeader wrongSize = header;
    wrongSize.width = 1920;
    const std::map<std::string, PipeServer::Talk> misdeeds = {
        { "silent", [](Connection& connection) { connection.WaitForClose(); } },
        { "slow",
            [&](Connection& connection) {
                connection.ReadRequest();
                connection.Write(&header, sizeof(header));
                for (size_t sent = 0; sent < header.pictureSize; sent += 10'000)
                {
                    connection.Write(&picture->pixels[sent], std::min<size_t>(10'000, header.pictureSize - sent));
                    connection.Wait(50);
                }
                connection.WaitForClose();
            } },
        { "half a picture",
            [&](Connection& connection) {
                connection.ReadRequest();
                connection.Write(&header, sizeof(header));
                connection.Write(picture->pixels.data(), half);
                connection.WaitForClose();
            } },
        { "gone in the middle",
            [&](Connection& connection) {
                connection.ReadRequest();
                connection.Write(&header, sizeof(header));
                connection.Write(picture->pixels.data(), half);
            } },
        { "wrong size",
            [&](Connection& connection) {
                connection.ReadRequest();
                connection.Write(&wrongSize, sizeof(wrongSize));
                connection.Write(picture->pixels.data(), header.pictureSize);
                connection.WaitForClose();
            } },
    };

    const RegisteredCamera camera;
    Viewer viewer(camera.Find().get());
    viewer.Read();
    const DWORD process = FindCameraService().id;
    for (const auto& [name, misdeed] : misdeeds)
    {
        double longestGap = 0;
        {
            PipeServer server(misdeed, SessionPipe());
            const double end = Now() + 6000;
            double last = Now();
            while (server.ConnectionCount() < 2) // After the first one the camera has given up and tries again
            {
                const Frame frame = viewer.Read();
                CHECK(frame.Brightness(viewer.CurrentFormat()) != 200);
                longestGap = std::max(longestGap, frame.arrival - last);
                last = frame.arrival;
                CHECK(last < end);
            }
        }
        Note(std::format("{}: longest gap {:.0f} ms", name, longestGap));
        CHECK_BETWEEN(0, longestGap, 500);

        FakeApp app(SessionPipe());
        app.Show(picture);
        viewer.ReadUntil([&](const Frame& frame) { return frame.Brightness(viewer.CurrentFormat()) == 200; });
    }
    CHECK_EQUAL(process, FindCameraService().id);
}

// The program that uses the camera decides whose pictures it gets. So nobody but Windows may say which one that is.
TEST(service, DoesNotBelieveTheCreatorWhichProgramUsesIt)
{
    const DWORD somebodyElse = FindCameraService().id;
    const RegisteredCamera camera([&](IMFAttributes* attributes) {
        THROW_IF_FAILED(attributes->SetUINT32(ClientProcessAttribute, somebodyElse));
    });
    FakeApp app(SessionPipe());
    app.Show(PlainPicture(1280, 720, 200));
    Viewer viewer(camera.Find().get());
    viewer.ReadUntil([&](const Frame& frame) { return frame.Brightness(viewer.CurrentFormat()) == 200; });
}

// A crash would end the process of the service and with it the cameras of all programs
TEST(service, DoesNotHarmTheCameraService)
{
    const RegisteredCamera camera;
    FakeApp app(SessionPipe());
    app.Show(PlainPicture(1280, 720, 200));
    const auto use = [&](int i) {
        Viewer viewer(camera.Find().get(), ExpectedFormats[i % ExpectedFormats.size()]);
        viewer.ReadUntil([&](const Frame& frame) { return frame.Brightness(viewer.CurrentFormat()) == 200; });
    };
    for (int i = 0; i < 12; ++i)
    {
        use(i);
    }
    const ServiceProcess before = FindCameraService();
    for (int i = 0; i < 36; ++i)
    {
        use(i);
    }
    const ServiceProcess after = FindCameraService();
    Note(std::format("after 36 programs: {:+} handles, {:+.1f} MB", static_cast<int>(after.handles - before.handles),
        after.megabytes - before.megabytes));
    CHECK_EQUAL(before.id, after.id);
    CHECK_BETWEEN(-INFINITY, 1.0 * after.handles - before.handles, 36);
    CHECK_BETWEEN(-INFINITY, after.megabytes - before.megabytes, 40);
}
