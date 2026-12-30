#include "pch.h"
#include "Camera.h"
#include "Pictures.h"
#include "PipeServer.h"
#include "Test.h"

namespace
{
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
