#include "pch.h"
#include "../src/Converter.h"
#include "Camera.h"
#include "Pictures.h"
#include "PipeServer.h"
#include "Reference.h"
#include "Test.h"

namespace
{
    constexpr BYTE Untouched = 0xCD;

    // Converts with gaps between the rows and checks that nothing outside of the picture changes
    std::vector<BYTE> ConvertWithGaps(Converter& converter, const Picture& picture, const Format& format, UINT32 gap)
    {
        const size_t pitch = static_cast<size_t>(format.Stride()) + gap;
        const size_t rows = format.SampleSize() / format.Stride();
        constexpr size_t Margin = 64;
        std::vector<BYTE> target(Margin + pitch * rows + Margin, Untouched);
        converter.Convert(picture, &target[Margin], static_cast<LONG>(pitch));

        std::vector<BYTE> result;
        for (size_t row = 0; row < rows; ++row)
        {
            const auto start = target.begin() + Margin + row * pitch;
            result.insert(result.end(), start, start + format.Stride());
            std::fill_n(start, format.Stride(), Untouched);
        }
        CHECK(std::ranges::all_of(target, [](BYTE value) { return value == Untouched; }));
        return result;
    }

    struct Difference
    {
        int largest = 0;
        double average = 0;
    };

    Difference Compare(const std::vector<BYTE>& expected, const std::vector<BYTE>& actual)
    {
        CHECK_EQUAL(expected.size(), actual.size());
        Difference difference;
        for (size_t i = 0; i < expected.size(); ++i)
        {
            const int error = std::abs(expected[i] - actual[i]);
            difference.largest = std::max(difference.largest, error);
            difference.average += 1.0 * error / expected.size();
        }
        return difference;
    }

    std::string NameOf(const Picture& picture, const Format& format)
    {
        return std::format("{}x{} with stride {}, matrix {}, range {} to {}", picture.width, picture.height, picture.stride,
            static_cast<int>(picture.matrix), static_cast<int>(picture.range), ::NameOf(format));
    }

    struct Color
    {
        const char* name;
        BYTE y;
        BYTE u;
        BYTE v;
    };

    // The same six colors in every coding, as published in tables on BT.601, BT.709 and JPEG
    constexpr size_t ColorCount = 6;
    constexpr Color Bt601Limited[ColorCount] = { { "black", 16, 128, 128 }, { "white", 235, 128, 128 },
        { "red", 81, 90, 240 }, { "green", 145, 54, 34 }, { "blue", 41, 240, 110 }, { "yellow", 210, 16, 146 } };
    constexpr Color Bt709Limited[ColorCount] = { { "black", 16, 128, 128 }, { "white", 235, 128, 128 },
        { "red", 63, 102, 240 }, { "green", 173, 42, 26 }, { "blue", 32, 240, 118 }, { "yellow", 219, 16, 138 } };
    constexpr Color Bt601Full[ColorCount] = { { "black", 0, 128, 128 }, { "white", 255, 128, 128 },
        { "red", 76, 85, 255 }, { "green", 150, 44, 21 }, { "blue", 29, 255, 107 }, { "yellow", 226, 1, 149 } };
    constexpr Color Bt709Full[ColorCount] = { { "black", 0, 128, 128 }, { "white", 255, 128, 128 },
        { "red", 54, 99, 255 }, { "green", 182, 30, 12 }, { "blue", 18, 255, 116 }, { "yellow", 237, 1, 140 } };

    const Color* ColorsOf(ColorMatrix matrix, ColorRange range)
    {
        if (range == ColorRange::Full)
        {
            return matrix == ColorMatrix::Bt709 ? Bt709Full : Bt601Full;
        }
        return matrix == ColorMatrix::Bt709 ? Bt709Limited : Bt601Limited;
    }
}

TEST(pictures, ConvertsLikeTheReference)
{
    std::minstd_rand random(2026);
    const auto pick = [&](UINT32 lowest, UINT32 highest) { return lowest + random() % (highest - lowest + 1); };
    const auto pickEven = [&](UINT32 lowest, UINT32 highest) { return 2 * pick(lowest / 2, highest / 2); };

    int worst = 0;
    double worstAverage = 0;
    for (int i = 0; i < 400; ++i)
    {
        const Format format{ random() % 2 ? MFVideoFormat_NV12 : MFVideoFormat_YUY2, pickEven(2, 200),
            random() % 4 ? pickEven(2, 200) : 720, 30 };
        const bool sameSize = random() % 4 == 0;
        const UINT32 width = sameSize ? std::max(format.width, 16u) : pickEven(16, 500);
        const UINT32 height = sameSize ? std::max(format.height, 16u) : pickEven(16, 500);
        const auto picture = NoisePicture(width, height, i, width + (random() % 2 ? pick(0, 70) : 0));
        picture->matrix = random() % 2 ? ColorMatrix::Bt709 : ColorMatrix::Bt601;
        picture->range = random() % 2 ? ColorRange::Limited : ColorRange::Full;

        Converter converter(format);
        const auto difference =
            Compare(ConvertSlowly(*picture, format), ConvertWithGaps(converter, *picture, format, pick(0, 40)));
        worst = std::max(worst, difference.largest);
        worstAverage = std::max(worstAverage, difference.average);
        if (difference.largest > 2 || difference.average > 0.5)
        {
            Fail(std::format("{}: differs by up to {}, on average {:.2f}", NameOf(*picture, format), difference.largest,
                     difference.average),
                __FILE__, __LINE__);
        }
    }
    Note(std::format("differs by at most {}, on average at most {:.2f}", worst, worstAverage));
}

// The limits of FRAME-PIPE.md with all formats the camera offers
TEST(pictures, ConvertsExtremeSizes)
{
    constexpr std::array<std::pair<UINT32, UINT32>, 5> Sizes{
        { { 16, 16 }, { 3840, 2160 }, { 3840, 16 }, { 16, 2160 }, { 2160, 2160 } }
    };
    for (const auto& [width, height] : Sizes)
    {
        const auto picture = NoisePicture(width, height, width, width == 2160 ? 8192 : 0);
        for (const Format& format : ExpectedFormats)
        {
            if (format.rate == 60)
            {
                continue; // The same pictures as at 30 fps
            }
            Converter converter(format);
            const auto result = ConvertWithGaps(converter, *picture, format, 0);
            if (format.height == 360)
            {
                CHECK(Compare(ConvertSlowly(*picture, format), result).largest <= 2);
            }
        }
    }
}

TEST(pictures, KeepsColors)
{
    for (const ColorMatrix matrix : { ColorMatrix::Bt601, ColorMatrix::Bt709 })
    {
        for (const ColorRange range : { ColorRange::Limited, ColorRange::Full })
        {
            for (const Format& format : ExpectedFormats)
            {
                const Color* colors = ColorsOf(matrix, range);
                const Color* expected = ColorsOf(format.height >= 720 ? ColorMatrix::Bt709 : ColorMatrix::Bt601,
                    ColorRange::Limited);
                Converter converter(format);
                for (size_t i = 0; i < ColorCount; ++i)
                {
                    const auto picture = PlainPicture(640, 360, colors[i].y, colors[i].u, colors[i].v);
                    picture->matrix = matrix;
                    picture->range = range;
                    const auto result = ConvertWithGaps(converter, *picture, format, 0);
                    const size_t middle = static_cast<size_t>(format.Stride()) * (format.height / 2) + format.width / 2;
                    const size_t chroma =
                        static_cast<size_t>(format.width) * (format.height + format.height / 4) + format.width / 2;
                    const bool isYuy2 = format.IsYuy2();
                    const int y = result[middle];
                    const int u = result[isYuy2 ? middle + 1 : chroma];
                    const int v = result[isYuy2 ? middle + 3 : chroma + 1];
                    if (std::abs(y - expected[i].y) > 2 || std::abs(u - expected[i].u) > 2 ||
                        std::abs(v - expected[i].v) > 2)
                    {
                        Fail(std::format("{} is {} {} {} instead of {} {} {}: {}", expected[i].name, y, u, v,
                                 expected[i].y, expected[i].u, expected[i].v, NameOf(*picture, format)),
                            __FILE__, __LINE__);
                    }
                }
            }
        }
    }
}

// A white picture of any shape must come out in the same shape, centered between black bars
TEST(pictures, KeepsTheShape)
{
    constexpr std::array<std::pair<UINT32, UINT32>, 6> Sizes{
        { { 1280, 720 }, { 720, 1280 }, { 1080, 1920 }, { 640, 480 }, { 1920, 800 }, { 1000, 1000 } }
    };
    for (const auto& [width, height] : Sizes)
    {
        const auto picture = PlainPicture(width, height, 235);
        for (const Format& format : ExpectedFormats)
        {
            Converter converter(format);
            const auto result = ConvertWithGaps(converter, *picture, format, 0);
            const UINT32 step = format.IsYuy2() ? 2 : 1;
            const auto isWhite = [&](UINT32 x, UINT32 y) {
                const BYTE luma = result[static_cast<size_t>(format.Stride()) * y + static_cast<size_t>(x) * step];
                CHECK(luma == 16 || luma == 235);
                return luma == 235;
            };

            // First and last white pixel in both directions, seen from the middle
            UINT32 left = 0;
            UINT32 right = 0;
            UINT32 top = 0;
            UINT32 bottom = 0;
            while (!isWhite(left, format.height / 2)) ++left;
            while (!isWhite(format.width - 1 - right, format.height / 2)) ++right;
            while (!isWhite(format.width / 2, top)) ++top;
            while (!isWhite(format.width / 2, format.height - 1 - bottom)) ++bottom;
            CHECK(left == 0 || top == 0);
            CHECK_BETWEEN(-2, static_cast<double>(left) - right, 2);
            CHECK_BETWEEN(-2, static_cast<double>(top) - bottom, 2);
            const double shape = 1.0 * (format.width - left - right) / (format.height - top - bottom);
            const double wanted = 1.0 * width / height;
            CHECK_BETWEEN(wanted * 0.99, shape, wanted * 1.01);
        }
    }
}

// From the pipe to the program. A picture that already has the right format must arrive without any change.
TEST(pictures, ArriveInTheProgram)
{
    FakeApp app;
    for (const GUID& subtype : { MFVideoFormat_NV12, MFVideoFormat_YUY2 })
    {
        const Format format{ subtype, 1280, 720, 60 };
        Viewer viewer(app.Name(), format);

        const auto exact = NoisePicture(1280, 720, 1, 2048);
        app.Show(exact);
        const auto expected = ConvertSlowly(*exact, format);
        const int tolerance = format.IsYuy2() ? 2 : 0; // YUY2 has twice as many rows with colors
        viewer.ReadUntil([&](const Frame& frame) { return Compare(expected, frame.pixels).largest <= tolerance; });

        const auto other = NoisePicture(1080, 1920, 2, 1088);
        other->matrix = ColorMatrix::Bt601;
        other->range = ColorRange::Full;
        app.Show(other);
        const auto otherExpected = ConvertSlowly(*other, format);
        viewer.ReadUntil([&](const Frame& frame) { return Compare(otherExpected, frame.pixels).largest <= 2; });
    }
}
