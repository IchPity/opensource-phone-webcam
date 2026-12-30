#include "pch.h"
#include "Pictures.h"
#include "PipeServer.h"
#include "Session.h"
#include "Test.h"

// The camera service runs for weeks and starts the camera again and again. Like the service, these tests use the source
// directly: the source reader, which programs use, leaves a small object of Media Foundation behind each time.

namespace
{
    // What this process holds at the moment
    struct Resources
    {
        double handles = 0;
        double threads = 0;
        double blocks = 0; // In all heaps
        double megabytes = 0;
    };

    Resources Count()
    {
        Resources resources;
        DWORD handles = 0;
        THROW_IF_WIN32_BOOL_FALSE(GetProcessHandleCount(GetCurrentProcess(), &handles));
        resources.handles = handles;

        const wil::unique_tool_help_snapshot snapshot(CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0));
        THREADENTRY32 thread{ .dwSize = sizeof(thread) };
        for (BOOL more = Thread32First(snapshot.get(), &thread); more; more = Thread32Next(snapshot.get(), &thread))
        {
            resources.threads += thread.th32OwnerProcessID == GetCurrentProcessId() ? 1 : 0;
        }

        std::array<HANDLE, 100> heaps{};
        const DWORD heapCount = GetProcessHeaps(static_cast<DWORD>(heaps.size()), heaps.data());
        for (const HANDLE heap : std::span(heaps).first(std::min<size_t>(heapCount, heaps.size())))
        {
            HeapLock(heap);
            PROCESS_HEAP_ENTRY entry{};
            while (HeapWalk(heap, &entry))
            {
                resources.blocks += (entry.wFlags & PROCESS_HEAP_ENTRY_BUSY) != 0 ? 1 : 0;
            }
            HeapUnlock(heap);
        }

        PROCESS_MEMORY_COUNTERS_EX memory{};
        THROW_IF_WIN32_BOOL_FALSE(GetProcessMemoryInfo(
            GetCurrentProcess(), reinterpret_cast<PROCESS_MEMORY_COUNTERS*>(&memory), sizeof(memory)));
        resources.megabytes = memory.PrivateUsage / 1024.0 / 1024.0;
        return resources;
    }

    // Runs the action first a few times, until all caches are filled, and then many times. It has to end everything that
    // it starts. What stays behind each time adds up to more than the limits.
    void CheckLeavesNothing(int times, const std::function<void(int times)>& action)
    {
        action(30);
        const Resources before = Count();
        action(times);
        const Resources after = Count();
        Note(std::format("{} times: {:+} handles, {:+} threads, {:+} blocks of memory, {:+.1f} MB", times,
            after.handles - before.handles, after.threads - before.threads, after.blocks - before.blocks,
            after.megabytes - before.megabytes));
        CHECK_BETWEEN(-INFINITY, after.handles - before.handles, times / 10.0);
        CHECK_BETWEEN(-INFINITY, after.threads - before.threads, 5);
        CHECK_BETWEEN(-INFINITY, after.blocks - before.blocks, times / 2.0);
        CHECK_BETWEEN(-INFINITY, after.megabytes - before.megabytes, 10);
    }

    const Format& FormatOf(int i)
    {
        return ExpectedFormats[i % ExpectedFormats.size()];
    }

    BYTE NextBrightness(const Session& session, const Format& format)
    {
        THROW_IF_FAILED(session.stream->RequestSample(nullptr));
        return CopyFrame(session.NextSample().get(), format).Brightness(format);
    }
}

TEST(lifecycle, LeavesNothingBehindAfterHundredsOfPrograms)
{
    const auto picture = PlainPicture(1280, 720, 200);
    CheckLeavesNothing(300, [&](int times) {
        FakeApp app;
        app.Show(picture);
        for (int i = 0; i < times; ++i)
        {
            Session session(app.Name());
            session.Start(FormatOf(i));
            CHECK_EQUAL(200, NextBrightness(session, FormatOf(i)));
        }
    });
}

TEST(lifecycle, LeavesNothingBehindWithoutAnApp)
{
    const Format format{ MFVideoFormat_NV12, 640, 360, 30 };
    CheckLeavesNothing(200, [&](int times) {
        for (int i = 0; i < times; ++i)
        {
            Session session(PipeServer::UniqueName());
            session.Start(format);
            CHECK(NextBrightness(session, format) != 200);
        }
    });
}

TEST(lifecycle, LeavesNothingBehindAfterHundredsOfFormatChanges)
{
    const auto picture = PlainPicture(1280, 720, 200);
    CheckLeavesNothing(300, [&](int times) {
        FakeApp app;
        app.Show(picture);
        Session session(app.Name());
        for (int i = 0; i < times; ++i)
        {
            session.Start(FormatOf(i));
            CHECK_EQUAL(200, NextBrightness(session, FormatOf(i)));
        }
    });
}

// Several threads call whatever they like at the same time. Any result is fine, but no crash, no hang and no leak.
TEST(lifecycle, SurvivesAnyOrderOfCalls)
{
    FakeApp app;
    app.Show(PlainPicture(640, 480, 200));
    std::atomic<int> changeCount = 0;
    std::atomic<int> requestCount = 0;
    std::atomic<int> sampleCount = 0;

    const auto change = [&](const Session& session, std::minstd_rand& random) {
        const PROPVARIANT now{};
        ++changeCount;
        switch (random() % 8)
        {
        case 0:
        case 1:
        case 2:
            // Fails if another thread has shut the source down
            wil::ResultFromException([&] {
                session.source->Start(session.Choose(FormatOf(random() % 100)).get(), nullptr, &now);
            });
            break;
        case 3:
            session.source->Stop();
            break;
        case 4:
        case 5:
            session.stream->SetStreamState(static_cast<MF_STREAM_STATE>(random() % 3));
            break;
        case 6:
        {
            wil::com_ptr<IMFVideoSampleAllocatorEx> allocator;
            THROW_IF_FAILED(MFCreateVideoSampleAllocatorEx(IID_PPV_ARGS(&allocator)));
            session.source.query<IMFSampleAllocatorControl>()->SetDefaultAllocator(0, allocator.get());
            break;
        }
        default:
            if (random() % 10 == 0)
            {
                session.source->Shutdown();
            }
        }
        SleepUntil(Now() + random() % 16);
    };
    const auto request = [&](const Session& session, std::minstd_rand& random) {
        ++requestCount;
        session.stream->RequestSample(nullptr);
        wil::com_ptr<IMFMediaEvent> event;
        session.source->GetEvent(MF_EVENT_FLAG_NO_WAIT, &event);
        if (SUCCEEDED(session.stream->GetEvent(MF_EVENT_FLAG_NO_WAIT, &event)))
        {
            MediaEventType type = MEUnknown;
            event->GetType(&type);
            sampleCount += type == MEMediaSample ? 1 : 0;
        }
        SleepUntil(Now() + random() % 2);
    };

    for (UINT32 round = 0; round < 40; ++round)
    {
        Session session(app.Name());
        session.Start();
        std::vector<std::jthread> callers;
        for (UINT32 caller = 0; caller < 4; ++caller)
        {
            callers.emplace_back([&, caller] {
                std::minstd_rand random(round * 10 + caller);
                const double end = Now() + 100;
                while (Now() < end)
                {
                    caller < 2 ? change(session, random) : request(session, random);
                }
            });
        }
    }
    Note(std::format("{} changes, {} requests, {} samples", changeCount.load(), requestCount.load(), sampleCount.load()));
    CHECK(sampleCount > 40);
}
