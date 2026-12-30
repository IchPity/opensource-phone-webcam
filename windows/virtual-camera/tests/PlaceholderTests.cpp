#include "pch.h"
#include "Camera.h"
#include "Pictures.h"
#include "PipeServer.h"
#include "Test.h"

namespace
{
    // The background is darker than everything else on the placeholder
    constexpr int Background = 32;

    struct Area
    {
        UINT32 left = UINT32_MAX;
        UINT32 top = UINT32_MAX;
        UINT32 right = 0;
        UINT32 bottom = 0;
    };

    // The part of the picture that differs from the background
    Area FindDrawing(const Frame& frame, const Format& format)
    {
        Area area;
        for (UINT32 y = 0; y < format.height; ++y)
        {
            for (UINT32 x = 0; x < format.width; ++x)
            {
                const size_t place = static_cast<size_t>(format.Stride()) * y + static_cast<size_t>(x) * (format.IsYuy2() ? 2 : 1);
                if (std::abs(frame.pixels[place] - frame.pixels[0]) > 4)
                {
                    area.left = std::min(area.left, x);
                    area.right = std::max(area.right, x);
                    area.top = std::min(area.top, y);
                    area.bottom = std::max(area.bottom, y);
                }
            }
        }
        return area;
    }
}

TEST(placeholder, IsCenteredInEveryFormat)
{
    Viewer viewer(PipeServer::UniqueName());
    for (const Format& format : ExpectedFormats)
    {
        viewer.SetFormat(format);
        const Frame frame = viewer.Read();
        CHECK_BETWEEN(20, frame.pixels[0], Background);
        const Area area = FindDrawing(frame, format);
        CHECK(area.left < area.right);
        CHECK(area.top < area.bottom);

        // The text fills much of the width, and everything stays clear of the borders that some programs cut off
        const double width = area.right - area.left + 1.0;
        CHECK_BETWEEN(0.5 * format.width, width, 0.8 * format.width);
        CHECK_BETWEEN(0.48 * format.width, (area.left + area.right) / 2.0, 0.52 * format.width);
        CHECK_BETWEEN(0.1 * format.height, area.top, 0.3 * format.height);
        CHECK_BETWEEN(0.7 * format.height, area.bottom, 0.9 * format.height);
    }
}

TEST(placeholder, StaysTheSame)
{
    Viewer viewer(PipeServer::UniqueName());
    const Frame first = viewer.Read();
    for (int i = 0; i < 20; ++i)
    {
        CHECK(viewer.Read().pixels == first.pixels);
    }
}

// Drawing it takes longer than the time between two frames. If that counted as age of the first frame, the second one
// would follow at once.
TEST(placeholder, IsFreshWhenItGoesOut)
{
    Viewer viewer(PipeServer::UniqueName());
    double age = INFINITY;
    for (const UINT32 rate : { 30, 60, 30, 60, 30 })
    {
        viewer.SetFormat({ MFVideoFormat_NV12, 1920, 1080, rate });
        age = std::min(age, viewer.Read().age); // The best of all, because the PC may be busy with other things
    }
    CHECK_BETWEEN(0, age, 15);
}

// The first frame must already be a real picture if there is one
TEST(placeholder, DoesNotFlashUpBeforeThePicture)
{
    FakeApp app;
    app.Show(PlainPicture(1280, 720, 200));
    for (int i = 0; i < 20; ++i)
    {
        Viewer viewer(app.Name());
        CHECK_EQUAL(200, viewer.Read().Brightness(viewer.CurrentFormat()));
    }
}

TEST(placeholder, AlternatesWithThePhoneWithoutAPause)
{
    FakeApp app;
    Viewer viewer(app.Name());
    const std::vector<BYTE> placeholder = viewer.Read().pixels;
    LONGLONG lastTime = 0;
    for (int i = 0; i < 10; ++i)
    {
        const bool phone = i % 2 == 0;
        const double start = Now();
        phone ? app.Show(PlainPicture(1280, 720, 200)) : app.ShowNothing();
        for (bool switched = false; !switched;)
        {
            const Frame frame = viewer.Read();
            CHECK(lastTime == 0 || frame.time - lastTime < 1'200'000);
            lastTime = frame.time;
            // Either the one or the other, but nothing in between
            const bool isPlaceholder = frame.pixels == placeholder;
            CHECK(isPlaceholder || frame.Brightness(viewer.CurrentFormat()) == 200);
            switched = isPlaceholder != phone;
        }
        CHECK_BETWEEN(0, Now() - start, 60);
    }
}
