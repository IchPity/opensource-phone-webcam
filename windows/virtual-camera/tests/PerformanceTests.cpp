#include "pch.h"
#include "Camera.h"
#include "Pictures.h"
#include "PipeServer.h"
#include "Test.h"

namespace
{
    // Processor cycles of the two threads of the camera DLL so far
    UINT64 CountCycles()
    {
        UINT64 total = 0;
        int count = 0;
        const wil::unique_tool_help_snapshot snapshot(CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0));
        THREADENTRY32 entry{ .dwSize = sizeof(entry) };
        for (BOOL more = Thread32First(snapshot.get(), &entry); more; more = Thread32Next(snapshot.get(), &entry))
        {
            if (entry.th32OwnerProcessID != GetCurrentProcessId())
            {
                continue;
            }
            const wil::unique_handle thread(OpenThread(THREAD_QUERY_LIMITED_INFORMATION, FALSE, entry.th32ThreadID));
            wil::unique_hlocal_string name;
            if (thread && SUCCEEDED(GetThreadDescription(thread.get(), &name)) &&
                std::wstring_view(name.get()).starts_with(L"Phone webcam"))
            {
                UINT64 cycles = 0;
                THROW_IF_WIN32_BOOL_FALSE(QueryThreadCycleTime(thread.get(), &cycles));
                total += cycles;
                ++count;
            }
        }
        CHECK_EQUAL(2, count);
        return total;
    }

    // Cycles that a thread uses up if it is busy for a whole second
    double CyclesPerSecond()
    {
        UINT64 before = 0;
        UINT64 after = 0;
        THROW_IF_WIN32_BOOL_FALSE(QueryThreadCycleTime(GetCurrentThread(), &before));
        const double end = Now() + 100;
        while (Now() < end)
        {
        }
        THROW_IF_WIN32_BOOL_FALSE(QueryThreadCycleTime(GetCurrentThread(), &after));
        return (after - before) * 10.0;
    }

    // Percent of one processor core that the camera needs, with a new picture for every frame
    double MeasureLoad(const Format& format, const std::vector<std::shared_ptr<Picture>>& pictures)
    {
        FakeApp app;
        const std::jthread phone([&](std::stop_token stop) {
            double next = Now();
            for (size_t i = 0; !stop.stop_requested(); ++i)
            {
                app.Show(pictures[i % pictures.size()]);
                next += 1000.0 / format.rate;
                SleepUntil(next);
            }
        });
        Viewer viewer(app.Name(), format);
        for (int i = 0; i < 10; ++i)
        {
            viewer.Read();
        }
        const UINT64 before = CountCycles();
        const double start = Now();
        for (UINT32 i = 0; i < 2 * format.rate; ++i)
        {
            viewer.Read();
        }
        const double seconds = (Now() - start) / 1000;
        return 100 * (CountCycles() - before) / seconds / CyclesPerSecond();
    }

    void CheckLoad(const char* name, const Format& format, UINT32 width, UINT32 height, ColorRange range, double limit)
    {
        std::vector<std::shared_ptr<Picture>> pictures;
        for (UINT32 seed = 0; seed < 4; ++seed)
        {
            pictures.push_back(NoisePicture(width, height, seed));
            pictures.back()->range = range;
        }
        const double load = MeasureLoad(format, pictures);
        Note(std::format("{} from {}x{}{}: {:.1f} % of one processor core", NameOf(format), width, height, name, load));
        CHECK_BETWEEN(0, load, limit);
    }
}

// The limits leave room for a slow PC that is busy with other things. Usually it is a fifth of that.
TEST(performance, NeedsLittleOfTheProcessor)
{
    const Format hd{ MFVideoFormat_NV12, 1920, 1080, 30 };
    CheckLoad("", hd, 1920, 1080, ColorRange::Limited, 15);
    CheckLoad("", hd, 1280, 720, ColorRange::Limited, 30);
    CheckLoad(" with other colors", { MFVideoFormat_YUY2, 1920, 1080, 30 }, 1280, 720, ColorRange::Full, 45);
    CheckLoad("", { MFVideoFormat_NV12, 1280, 720, 30 }, 1920, 1080, ColorRange::Limited, 30);
}

TEST(performance, NeedsAlmostNothingForThePlaceholder)
{
    Viewer viewer(PipeServer::UniqueName(), { MFVideoFormat_NV12, 1920, 1080, 30 });
    viewer.Read();
    const UINT64 before = CountCycles();
    const double start = Now();
    for (int i = 0; i < 45; ++i)
    {
        viewer.Read();
    }
    const double load = 100 * (CountCycles() - before) / ((Now() - start) / 1000) / CyclesPerSecond();
    Note(std::format("{:.1f} % of one processor core", load));
    CHECK_BETWEEN(0, load, 10);
}
