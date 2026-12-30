#include "pch.h"
#include "Reference.h"

namespace
{
    struct Plane
    {
        const BYTE* values;
        UINT32 width;
        UINT32 height;
        UINT32 stride;
        UINT32 step; // Bytes from one value to the next in a row
    };

    // The value at any place between the values of a plane. Their distance in the result decides how much is averaged.
    double ValueAt(const Plane& plane, double x, double y, double distanceX, double distanceY)
    {
        const double radiusX = std::max(distanceX, 1.0);
        const double radiusY = std::max(distanceY, 1.0);
        double sum = 0;
        double total = 0;
        for (int row = static_cast<int>(std::floor(y - radiusY)); row <= y + radiusY; ++row)
        {
            for (int column = static_cast<int>(std::floor(x - radiusX)); column <= x + radiusX; ++column)
            {
                const double weight =
                    std::max(0.0, 1 - std::abs(column - x) / radiusX) * std::max(0.0, 1 - std::abs(row - y) / radiusY);
                const size_t knownRow = std::clamp<int>(row, 0, plane.height - 1);
                const size_t knownColumn = std::clamp<int>(column, 0, plane.width - 1);
                sum += weight * plane.values[knownRow * plane.stride + knownColumn * plane.step];
                total += weight;
            }
        }
        return sum / total;
    }

    struct Yuv
    {
        double y;
        double u;
        double v;
    };

    Yuv ConvertColor(Yuv color, ColorMatrix matrix, ColorRange range, ColorMatrix newMatrix)
    {
        const bool full = range == ColorRange::Full;
        const double y = full ? color.y / 255 : (color.y - 16) / 219;
        const double u = (color.u - 128) / (full ? 255 : 224);
        const double v = (color.v - 128) / (full ? 255 : 224);

        const LumaWeights from = LumaWeightsOf(matrix);
        const double red = y + 2 * (1 - from.red) * v;
        const double blue = y + 2 * (1 - from.blue) * u;
        const double green = (y - from.red * red - from.blue * blue) / (1 - from.red - from.blue);

        const LumaWeights to = LumaWeightsOf(newMatrix);
        const double newY = to.red * red + (1 - to.red - to.blue) * green + to.blue * blue;
        return { 16 + 219 * newY, 128 + 224 * (blue - newY) / (2 * (1 - to.blue)),
            128 + 224 * (red - newY) / (2 * (1 - to.red)) };
    }

    BYTE ToByte(double value)
    {
        return static_cast<BYTE>(std::clamp(std::lround(value), 0l, 255l));
    }
}

std::vector<BYTE> ConvertSlowly(const Picture& picture, const Format& format)
{
    // The largest area with the same shape, even in size and position
    const double scale =
        std::min(1.0 * format.width / picture.width, 1.0 * format.height / picture.height);
    const UINT32 width = std::max(2 * std::lround(picture.width * scale / 2), 2l);
    const UINT32 height = std::max(2 * std::lround(picture.height * scale / 2), 2l);
    const UINT32 left = (format.width - width) / 4 * 2;
    const UINT32 top = (format.height - height) / 4 * 2;
    const double distanceX = 1.0 * picture.width / width;
    const double distanceY = 1.0 * picture.height / height;

    const Plane luma{ picture.Luma(), picture.width, picture.height, picture.stride, 1 };
    const Plane blue{ picture.Chroma(), picture.width / 2, picture.height / 2, picture.stride, 2 };
    const Plane red{ picture.Chroma() + 1, picture.width / 2, picture.height / 2, picture.stride, 2 };
    const UINT32 rowsPerChroma = format.IsYuy2() ? 1 : 2;

    // Black
    std::vector<BYTE> result(format.SampleSize(), BYTE{ 128 });
    for (size_t i = 0; i < static_cast<size_t>(format.width) * format.height; ++i)
    {
        result[format.IsYuy2() ? 2 * i : i] = 16;
    }

    for (UINT32 y = 0; y < height; ++y)
    {
        for (UINT32 x = 0; x < width; ++x)
        {
            // Two pixels in a row share their color, whose place is that of the left one: a quarter into the pair.
            // In NV12 two rows also share it, whose place is in the middle between them.
            const double colorX = (x / 2 + 0.25) * distanceX - 0.25;
            const double colorDistanceY = distanceY * rowsPerChroma / 2;
            const double colorY = (y / rowsPerChroma + 0.5) * colorDistanceY - 0.5;
            const Yuv color = ConvertColor(
                { ValueAt(luma, (x + 0.5) * distanceX - 0.5, (y + 0.5) * distanceY - 0.5, distanceX, distanceY),
                    ValueAt(blue, colorX, colorY, distanceX, colorDistanceY),
                    ValueAt(red, colorX, colorY, distanceX, colorDistanceY) },
                picture.matrix, picture.range, format.Matrix());

            const size_t row = static_cast<size_t>(top) + y;
            const size_t column = static_cast<size_t>(left) + x;
            if (format.IsYuy2())
            {
                result[row * format.Stride() + 2 * column] = ToByte(color.y);
                result[row * format.Stride() + 2 * column + 1] = ToByte(x % 2 == 0 ? color.u : color.v);
            }
            else
            {
                result[row * format.width + column] = ToByte(color.y);
                result[(format.height + row / 2) * format.width + column] = ToByte(x % 2 == 0 ? color.u : color.v);
            }
        }
    }
    return result;
}
