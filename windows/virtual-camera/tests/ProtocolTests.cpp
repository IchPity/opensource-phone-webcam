#include "pch.h"
#include "Camera.h"
#include "Pictures.h"
#include "PipeServer.h"
#include "Test.h"
#include "TestVectors.h"

// What the camera does if the other end of the pipe breaks the rules, by mistake or on purpose

namespace
{
    std::vector<BYTE> BytesOf(const FrameHeader& header)
    {
        const auto start = reinterpret_cast<const BYTE*>(&header);
        return { start, start + sizeof(header) };
    }

    FrameHeader ValidHeader(UINT64 sequence)
    {
        return HeaderFor(*PlainPicture(1280, 720, 0), sequence);
    }

    // Sends a good picture first, then the bytes, and checks that the camera hangs up and shows its placeholder
    void CheckHangsUp(const std::string& name, const std::vector<BYTE>& bytes)
    {
        const auto good = PlainPicture(1280, 720, 200);
        std::atomic<bool> hungUp = false;
        PipeServer server([&](Connection& connection) {
            connection.ReadRequest();
            const FrameHeader header = HeaderFor(*good, 1);
            connection.Write(&header, sizeof(header));
            connection.Write(good->pixels.data(), header.pictureSize);
            connection.ReadRequest();
            connection.Write(bytes.data(), bytes.size());
            const auto leave = wil::scope_exit([&] { hungUp = true; });
            // Far more than any picture, so that the camera would take it if it did not notice
            const std::vector<BYTE> more(1'000'000);
            for (int i = 0; i < 30; ++i)
            {
                connection.Write(more.data(), more.size());
            }
            connection.WaitForClose();
        });

        Viewer viewer(server.Name());
        const Format& format = viewer.CurrentFormat();
        CHECK_EQUAL(200, viewer.Read().Brightness(format));
        try
        {
            const Frame next =
                viewer.ReadUntil([&](const Frame& frame) { return frame.Brightness(format) != 200; }, 1000);
            CHECK_BETWEEN(20, next.pixels[0], 32); // The background of the placeholder
            WAIT_FOR(hungUp.load(), 500);
        }
        catch (const std::exception& error)
        {
            Fail(std::format("{}: {}", name, error.what()), __FILE__, __LINE__);
        }
    }
}

TEST(protocol, AcceptsTheExamples)
{
    for (const Message& message : ReadTestVectors(L"responses"))
    {
        std::vector<BYTE> pixels(message.pictureSize, BYTE{ 200 });
        std::atomic<UINT64> lastSequence = UINT64_MAX;
        PipeServer server([&](Connection& connection) {
            connection.ReadRequest();
            connection.Write(message.bytes.data(), message.bytes.size());
            connection.Write(pixels.data(), pixels.size());
            lastSequence = connection.ReadRequest().lastSequence;
            connection.WaitForClose();
        });
        Viewer viewer(server.Name());
        CHECK_EQUAL(message.hasPicture, viewer.Read().Brightness(viewer.CurrentFormat()) == 200);
        WAIT_FOR(lastSequence.load() != UINT64_MAX, 1000);
        CHECK_EQUAL(message.hasPicture ? 42u : 0u, lastSequence.load());
    }
}

TEST(protocol, RejectsTheInvalidExamples)
{
    const auto messages = ReadTestVectors(L"invalidResponses");
    CHECK(messages.size() >= 17);
    for (const Message& message : messages)
    {
        CheckHangsUp(message.name, message.bytes);
    }
}

TEST(protocol, RejectsWhatIsOutOfOrder)
{
    CheckHangsUp("the same frame again", BytesOf(ValidHeader(1)));
    CheckHangsUp("sequence number 0", BytesOf(ValidHeader(0)));
    FrameHeader header = ValidHeader(2);
    header.reserved = 1;
    CheckHangsUp("reserved field", BytesOf(header));
}

// The app dies or lies in the middle of a message
TEST(protocol, SurvivesTruncatedMessages)
{
    const auto picture = PlainPicture(1280, 720, 200);
    const FrameHeader header = HeaderFor(*picture, 1);
    for (const size_t size : { size_t{ 0 }, size_t{ 1 }, size_t{ 63 }, size_t{ 64 }, size_t{ 65 }, size_t{ 1'000'000 } })
    {
        PipeServer server([&](Connection& connection) {
            connection.ReadRequest();
            connection.Write(&header, std::min(size, sizeof(header)));
            if (size > sizeof(header))
            {
                connection.Write(picture->pixels.data(), size - sizeof(header));
            }
        });
        Viewer viewer(server.Name());
        CHECK(viewer.Read().Brightness(viewer.CurrentFormat()) != 200);
        WAIT_FOR(server.ConnectionCount() >= 2, 1500); // It tries again
        CHECK(viewer.Read().Brightness(viewer.CurrentFormat()) != 200);
    }
}

TEST(protocol, PutsSlowMessagesTogether)
{
    const auto picture = NoisePicture(1280, 720, 5);
    const FrameHeader header = HeaderFor(*picture, 1);
    PipeServer server([&](Connection& connection) {
        connection.ReadRequest();
        for (const BYTE& byte : std::span(reinterpret_cast<const BYTE*>(&header), sizeof(header)))
        {
            connection.Write(&byte, 1);
        }
        std::minstd_rand random(3);
        for (size_t sent = 0; sent < header.pictureSize;)
        {
            const size_t size = std::min<size_t>(1 + random() % 5000, header.pictureSize - sent);
            connection.Write(&picture->pixels[sent], size);
            sent += size;
        }
        connection.WaitForClose();
    });
    Viewer viewer(server.Name());
    viewer.ReadUntil([&](const Frame& frame) { return std::ranges::equal(frame.pixels, std::span(picture->pixels).first(frame.pixels.size())); });
}

// An app that answers nothing or stops in the middle must not stop the program or the end of the camera
TEST(protocol, DoesNotWaitForAHangingApp)
{
    const auto picture = PlainPicture(1280, 720, 200);
    const FrameHeader header = HeaderFor(*picture, 1);
    for (const size_t size : { size_t{ 0 }, size_t{ 10 }, sizeof(header), sizeof(header) + 500'000 })
    {
        PipeServer server([&](Connection& connection) {
            connection.ReadRequest();
            connection.Write(&header, std::min(size, sizeof(header)));
            if (size > sizeof(header))
            {
                connection.Write(picture->pixels.data(), size - sizeof(header));
            }
            connection.WaitForClose();
        });
        double end = 0;
        {
            Viewer viewer(server.Name());
            const double start = Now();
            CHECK_BETWEEN(0, viewer.Read().arrival - start, 500);
            for (int i = 0; i < 10; ++i)
            {
                viewer.Read();
            }
            CHECK_BETWEEN(0, Now() - start, 1000);
            if (size == 10)
            {
                WAIT_FOR(server.ConnectionCount() >= 2, 3000); // It gives up and tries again
            }
            end = Now();
        }
        CHECK_BETWEEN(0, Now() - end, 100);
    }
}

// An app that never waits must not keep the camera service busy
TEST(protocol, DoesNotSpin)
{
    std::atomic<int> count = 0;
    PipeServer server([&](Connection& connection) {
        const FrameHeader nothing{ .magic = 0x53465750, .version = 1, .size = 64, .status = FrameStatus::NoNewerFrame };
        for (;;)
        {
            connection.ReadRequest();
            connection.Write(&nothing, sizeof(nothing));
            ++count;
        }
    });
    Viewer viewer(server.Name());
    viewer.Read();
    count = 0;
    std::this_thread::sleep_for(std::chrono::seconds(1));
    CHECK_BETWEEN(20, count, 220);
}

// Random bytes, and valid headers with random changes, on many connections at the same time
TEST(protocol, SurvivesRandomMessages)
{
    std::atomic<UINT32> seed = 0;
    PipeServer server([&](Connection& connection) {
        std::minstd_rand random(++seed);
        std::vector<BYTE> picture(1 + random() % 5'000'000);
        std::ranges::generate(picture, [&] { return static_cast<BYTE>(random() >> 8); });
        for (UINT64 sequence = 1;; ++sequence)
        {
            connection.ReadRequest();
            const UINT32 width = 2 * (8 + random() % 1913);
            const UINT32 height = 2 * (8 + random() % 1073);
            std::vector<BYTE> header = BytesOf(HeaderFor(
                { .width = width, .height = height, .stride = std::min(width + random() % 200, 8192u) }, sequence));
            for (UINT32 changes = random() % 3; changes > 0; --changes)
            {
                header[random() % header.size()] = static_cast<BYTE>(random() >> 8);
            }
            connection.Write(header.data(), header.size());
            for (UINT32 left = width * height * 2; left > 0;)
            {
                const UINT32 size = std::min(left, static_cast<UINT32>(picture.size()));
                connection.Write(picture.data(), size);
                left -= size;
            }
        }
    });

    std::vector<std::jthread> programs;
    std::atomic<int> problems = 0;
    for (size_t i = 0; i < 6; ++i)
    {
        programs.emplace_back([&, i] {
            try
            {
                Viewer viewer(server.Name(), ExpectedFormats[i * 2 % ExpectedFormats.size()]);
                const double end = Now() + 4000;
                while (Now() < end)
                {
                    viewer.Read();
                }
            }
            catch (const std::exception&)
            {
                ++problems;
            }
        });
    }
    programs.clear();
    CHECK_EQUAL(0, problems.load());
    Note(std::format("{} connections", server.ConnectionCount()));
}
