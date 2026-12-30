#include "pch.h"
#include "Camera.h"
#include "RegisteredCamera.h"
#include "Test.h"

// Together with the real Windows app and a simulated phone, which have to run already. Goes through the camera service of
// Windows if the camera is registered there, otherwise the DLL is loaded directly.

namespace
{
    // The camera that the app has created, or its DLL inside this program if the camera is not registered
    wil::com_ptr<IMFActivate> FindCameraOfTheApp()
    {
        if (IsCameraRegistered())
        {
            wil::com_ptr<IMFActivate> camera;
            WAIT_FOR((camera = FindCamera()) != nullptr, 10'000);
            return camera;
        }
        Note("directly from the DLL, because the camera is not registered");
        const auto activator = CreateActivator(L"");
        THROW_IF_FAILED(activator->SetUINT32(ClientProcessAttribute, GetCurrentProcessId()));
        return activator;
    }

    // The simulated phone paints the number of each picture into its lower left corner, see FrameCode.cs there. Its
    // pictures are 16:9, so a camera picture of another shape has bars above and below.
    std::optional<UINT32> NumberOf(const Frame& frame, const Format& format)
    {
        constexpr UINT32 Squares = 24;
        const UINT32 height = format.width * 9 / 16;
        const UINT32 bottom = (format.height + height) / 2;
        const UINT32 size = height / 45 & ~1u;
        const UINT32 row = bottom - size - size / 2;
        UINT32 bits = 0;
        for (UINT32 i = 0; i < Squares; ++i)
        {
            const UINT32 column = size * (i + 1) + size / 2;
            const size_t offset = static_cast<size_t>(row) * format.Stride() + column * (format.IsYuy2() ? 2 : 1);
            bits = bits << 1 | (frame.pixels[offset] > 125 ? 1 : 0);
        }
        const UINT32 number = bits >> 4 & 0xFFFF;
        const UINT32 check = (number >> 12 ^ number >> 8 ^ number >> 4 ^ number) & 0xF;
        return bits == (0b1010u << 20 | number << 4 | check) ? std::optional(number) : std::nullopt;
    }
}

TEST(app, ShowsThePhoneInEveryFormat)
{
    Viewer viewer(FindCameraOfTheApp().get());
    for (const Format& format : ExpectedFormats)
    {
        const double start = Now();
        viewer.SetFormat(format);
        // The camera of the phone only runs while a program uses it, so it may have to start first
        const Frame first = viewer.ReadUntil([&](const Frame& frame) { return NumberOf(frame, format).has_value(); }, 10'000);
        Note(std::format("{}: first picture of the phone after {:.0f} ms", NameOf(format), first.arrival - start));
        for (int i = 0; i < 10; ++i)
        {
            CHECK(NumberOf(viewer.Read(), format).has_value());
        }
    }
}

TEST(app, ShowsThePicturesInOrder)
{
    Viewer viewer(FindCameraOfTheApp().get());
    for (const Format& format : { ExpectedFormats[0], ExpectedFormats[3] })
    {
        viewer.SetFormat(format);
        viewer.ReadUntil([&](const Frame& frame) { return NumberOf(frame, format).has_value(); }, 10'000);

        const Frame first = viewer.Read();
        Frame last = first;
        int count = 0;
        int repeated = 0;
        int sent = 0; // By the phone in the same time
        double longestGap = 0;
        while (last.arrival < first.arrival + 5000)
        {
            Frame frame = viewer.Read();
            const int step = static_cast<INT16>(NumberOf(frame, format).value() - NumberOf(last, format).value());
            CHECK(step >= 0);
            ++count;
            repeated += step == 0 ? 1 : 0;
            sent += step;
            longestGap = std::max(longestGap, frame.arrival - last.arrival);
            last = std::move(frame);
        }

        const double seconds = (last.arrival - first.arrival) / 1000;
        const double possible = std::min<double>(sent, format.rate * seconds);
        Note(std::format("{}: {:.1f} fps from a phone with {:.1f} fps, {} repeated, {} missing, longest gap {:.0f} ms",
            NameOf(format), count / seconds, sent / seconds, repeated, std::max(0.0, std::round(possible - (count - repeated))),
            longestGap));
        CHECK_BETWEEN(0.9 * possible, count - repeated, 1.05 * possible);
        CHECK(count <= 1.05 * format.rate * seconds);
    }
}
