#pragma once

#include "Formats.h"

// How each row or column of a scaled picture is put together from those of the original
struct Filter
{
    UINT32 taps = 0;             // Number of originals per result. 0 if the size stays the same
    std::vector<UINT32> starts;  // The first original for each result
    std::vector<short> weights;  // One per tap for each result, in units of 1/16384
};

// Scales one plane of an NV12 picture row by row, so that the work stays in the processor cache
class PlaneScaler
{
public:
    // Chroma rows consist of pairs with a value for blue and one for red. Widths count these pairs, not bytes.
    void Prepare(bool isChroma, UINT32 width, UINT32 height, UINT32 newWidth, UINT32 newHeight);

    // Returns a row of the scaled plane. It is valid until the next call.
    const BYTE* Row(const BYTE* plane, UINT32 stride, UINT32 row);

private:
    void Blend(const BYTE* rows, UINT32 stride, const short* weights);
    void ScaleLuma(const BYTE* row);
    void ScaleChroma(const BYTE* row);

    bool m_isChroma = false;
    Filter m_rowFilter;
    Filter m_columnFilter;
    std::vector<BYTE> m_blended;
    std::vector<BYTE> m_scaled;
};

// Factors from one kind of YUV to another, in units of 1/16384
struct ColorConversion
{
    short black; // Luma value of black in the original
    short yFromY, yFromU, yFromV;
    short uFromU, uFromV;
    short vFromU, vFromV;
};

// Turns pictures of any size and color coding into the format a program has chosen. The aspect ratio stays, the rest of
// the target is black.
class Converter
{
public:
    explicit Converter(const Format& format);

    // Writes the whole target. The pitch is the distance from row to row in bytes.
    void Convert(const Picture& picture, BYTE* target, LONG pitch);

private:
    void Prepare(const Picture& picture);
    void PaintBlack(BYTE* target, LONG pitch) const;
    void ConvertLuma(const BYTE* luma, const BYTE* chroma, BYTE* target) const;
    void ConvertChroma(const BYTE* chroma, BYTE* target) const;
    void WriteYuy2(const BYTE* luma, const BYTE* chroma, BYTE* target) const;

    const Format m_format;

    // Prepared for pictures like the last one
    UINT32 m_sourceWidth = 0;
    UINT32 m_sourceHeight = 0;
    ColorMatrix m_sourceMatrix{};
    ColorRange m_sourceRange{};

    // Part of the target that the picture covers
    UINT32 m_left = 0;
    UINT32 m_top = 0;
    UINT32 m_width = 0;
    UINT32 m_height = 0;

    PlaneScaler m_lumaScaler;
    PlaneScaler m_chromaScaler;
    std::optional<ColorConversion> m_colors;
    std::vector<BYTE> m_lumaRow;
    std::vector<BYTE> m_chromaRow;
};
