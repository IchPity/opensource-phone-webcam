#include "pch.h"
#include "Camera.h"
#include "Movie.h"
#include "Pictures.h"
#include "PipeServer.h"
#include "Test.h"

namespace
{
    double Milliseconds(LONGLONG time)
    {
        return time / 10'000.0;
    }

    // The camera may need a moment to find the app
    Frame WaitForMovie(Viewer& viewer)
    {
        return viewer.ReadUntil(
            [&](const Frame& frame) { return frame.Brightness(viewer.CurrentFormat()) >= Movie::Darkest; });
    }

    // Reads for some seconds and checks that frames come as promised: at most at the rate of the format, at least at
    // the wanted one, without a longer pause and with increasing time stamps
    std::vector<Frame> Watch(Viewer& viewer, double duration, double lowestRate, double longestPause)
    {
        const double interval = 1000.0 / viewer.CurrentFormat().rate;
        std::vector<Frame> frames;
        frames.push_back(WaitForMovie(viewer));
        const double end = Now() + duration;
        while (Now() < end)
        {
            Frame frame = viewer.Read();
            frame.pixels = { frame.Brightness(viewer.CurrentFormat()) };
            const Frame& last = frames.back();
            CHECK_BETWEEN(0.5 * interval, Milliseconds(frame.time - last.time), longestPause);
            frames.push_back(std::move(frame));
        }

        // Between any two frames there is room for all in between, except for the tolerance towards uneven pictures
        for (size_t i = 0; i < frames.size(); ++i)
        {
            for (size_t j = i + 1; j < frames.size(); ++j)
            {
                const double time = Milliseconds(frames[j].time - frames[i].time);
                CHECK_BETWEEN((j - i - 0.35) * interval, time, INFINITY);
            }
        }

        const double rate = 1000 * (frames.size() - 1) / Milliseconds(frames.back().time - frames.front().time);
        Note(std::format("{}: {:.1f} fps", NameOf(viewer.CurrentFormat()), rate));
        CHECK_BETWEEN(lowestRate, rate, viewer.CurrentFormat().rate * 1.02);
        return frames;
    }
}

TEST(timing, KeepsTheRateOfTheFormat)
{
    FakeApp app;
    std::minstd_rand random(1);
    // A phone that sends 60 pictures per second, unevenly
    const Movie movie(app, [&] { return 1000.0 / 60 + static_cast<double>(random() % 9) - 4; });
    Viewer viewer(app.Name());
    for (const Format& format : { Format{ MFVideoFormat_NV12, 1280, 720, 30 }, Format{ MFVideoFormat_NV12, 1280, 720, 60 } })
    {
        viewer.SetFormat(format);
        Watch(viewer, 2000, format.rate * 0.9, 100);
    }
}

TEST(timing, FollowsASlowerPhone)
{
    FakeApp app;
    // A phone in the dark
    const Movie movie(app, [] { return 1000.0 / 15; });
    Viewer viewer(app.Name());
    const auto frames = Watch(viewer, 2000, 14, 110);
    for (size_t i = 1; i < frames.size(); ++i)
    {
        CHECK(frames[i].pixels != frames[i - 1].pixels); // Each picture once
    }
}

TEST(timing, DeliversNewPicturesAtOnce)
{
    FakeApp app;
    std::minstd_rand random(2);
    const Movie movie(app, [&] { return 40.0 + random() % 30; });
    Viewer viewer(app.Name());
    WaitForMovie(viewer);

    std::vector<double> delays;
    BYTE last = 0;
    while (delays.size() < 50)
    {
        const Frame frame = viewer.Read();
        const BYTE brightness = frame.Brightness(viewer.CurrentFormat());
        if (brightness != last)
        {
            delays.push_back(frame.arrival - movie.TimeOf(brightness));
            last = brightness;
        }
    }
    std::ranges::sort(delays);
    Note(std::format("from the app to the program in {:.1f} ms, at most {:.1f} ms", delays[delays.size() / 2], delays.back()));
    CHECK_BETWEEN(0, delays[delays.size() / 2], 6);
    CHECK_BETWEEN(0, delays[delays.size() * 9 / 10], 15);
}

TEST(timing, RepeatsTheLastPicture)
{
    FakeApp app;
    Viewer viewer(app.Name());
    app.Show(PlainPicture(1280, 720, 99));
    viewer.ReadUntil([&](const Frame& frame) { return frame.Brightness(viewer.CurrentFormat()) == 99; });
    for (const Frame& frame : Watch(viewer, 1500, 26, 120))
    {
        CHECK_EQUAL(99, frame.pixels.front());
    }
}

TEST(timing, HandsBackTheTokens)
{
    // Programs that ask for several frames at once tell the answers apart by the token of each request
    const FakeApp app;
    wil::com_ptr<IMFMediaSource> source;
    THROW_IF_FAILED(CreateActivator(app.Name())->ActivateObject(IID_PPV_ARGS(&source)));
    const auto shutdown = wil::scope_exit([&] { source->Shutdown(); });
    wil::com_ptr<IMFPresentationDescriptor> presentation;
    THROW_IF_FAILED(source->CreatePresentationDescriptor(&presentation));
    const PROPVARIANT now{};
    THROW_IF_FAILED(source->Start(presentation.get(), nullptr, &now));
    wil::com_ptr<IMFMediaEvent> event;
    THROW_IF_FAILED(source->GetEvent(0, &event));
    wil::unique_prop_variant value;
    THROW_IF_FAILED(event->GetValue(&value));
    const auto stream = wil::com_query<IMFMediaStream>(value.punkVal);

    std::vector<wil::com_ptr<IMFAttributes>> tokens(4);
    for (auto& token : tokens)
    {
        THROW_IF_FAILED(MFCreateAttributes(&token, 0));
        THROW_IF_FAILED(stream->RequestSample(token.get()));
    }
    THROW_IF_FAILED(stream->RequestSample(nullptr));

    THROW_IF_FAILED(stream->GetEvent(0, event.put()));
    MediaEventType type = MEUnknown;
    THROW_IF_FAILED(event->GetType(&type));
    CHECK_EQUAL(UINT32{ MEStreamStarted }, static_cast<UINT32>(type));
    for (size_t i = 0; i < tokens.size() + 1; ++i)
    {
        THROW_IF_FAILED(stream->GetEvent(0, event.put()));
        THROW_IF_FAILED(event->GetValue(value.reset_and_addressof()));
        const auto sample = wil::com_query<IMFSample>(value.punkVal);
        wil::com_ptr<IUnknown> token;
        const HRESULT result = sample->GetUnknown(MFSampleExtension_Token, IID_PPV_ARGS(&token));
        if (i < tokens.size())
        {
            CHECK_RESULT(S_OK, result);
            CHECK(token == tokens[i].query<IUnknown>());
        }
        else
        {
            CHECK_RESULT(MF_E_ATTRIBUTENOTFOUND, result);
        }
    }
}
