#pragma once

// The values are those of protocol/FRAME-PIPE.md

enum class ColorMatrix : UINT32
{
    Bt601 = 1,
    Bt709 = 2,
};

enum class ColorRange : UINT32
{
    Limited = 1,
    Full = 2,
};

// Shares of red and blue in the luma value. The rest is green.
struct LumaWeights
{
    double red;
    double blue;
};

constexpr LumaWeights LumaWeightsOf(ColorMatrix matrix)
{
    return matrix == ColorMatrix::Bt709 ? LumaWeights{ 0.2126, 0.0722 } : LumaWeights{ 0.299, 0.114 };
}

// An NV12 picture: all rows of the luma plane, then all rows of the chroma plane
struct Picture
{
    // The converter reads whole vectors, so it may touch this many bytes behind the last row
    static constexpr size_t Padding = 16;

    UINT32 width = 0;
    UINT32 height = 0;
    UINT32 stride = 0;
    ColorMatrix matrix = ColorMatrix::Bt709;
    ColorRange range = ColorRange::Limited;
    INT64 captureTime = 0; // In ticks of QueryPerformanceCounter, 0 if unknown. Only for measuring
    std::vector<BYTE> pixels;

    const BYTE* Luma() const
    {
        return pixels.data();
    }

    const BYTE* Chroma() const
    {
        return pixels.data() + static_cast<size_t>(stride) * height;
    }
};
