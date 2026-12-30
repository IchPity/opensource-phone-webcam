#include "pch.h"
#include "Converter.h"
#include "Simd.h"

namespace
{
    constexpr int One = 16384; // The unit of all factors
    constexpr UINT32 VectorLength = 8;

    constexpr UINT32 RoundUp(UINT32 value, UINT32 multiple)
    {
        return (value + multiple - 1) / multiple * multiple;
    }

    // Weights in the shape of a triangle: interpolates when enlarging, averages when shrinking.
    // The center is the place of a sample within its position: 0.5 for the middle.
    Filter MakeFilter(UINT32 size, UINT32 newSize, double center, UINT32 tapMultiple)
    {
        Filter filter;
        if (size == newSize)
        {
            return filter;
        }

        const double ratio = static_cast<double>(size) / newSize;
        const double radius = std::max(ratio, 1.0);
        const int reach = static_cast<int>(std::ceil(2 * radius));
        const int last = static_cast<int>(size) - 1;
        const int needed = std::min(reach, last + 1);
        filter.taps = RoundUp(needed, tapMultiple);
        filter.starts.resize(newSize);
        filter.weights.resize(static_cast<size_t>(newSize) * filter.taps);

        for (UINT32 i = 0; i < newSize; ++i)
        {
            const double middle = (i + center) * ratio - center;
            const int first = static_cast<int>(std::floor(middle - radius)) + 1;
            const int start = std::clamp(first, 0, last + 1 - needed);
            const auto weight = [&](int position) {
                return std::max(0.0, 1 - std::abs(position - middle) / radius);
            };

            double total = 0;
            for (int position = first; position < first + reach; ++position)
            {
                total += weight(position);
            }

            // Rounding the running sum instead of each weight makes them add up to exactly one
            short* weights = &filter.weights[static_cast<size_t>(i) * filter.taps];
            double sum = 0;
            int done = 0;
            for (int position = first; position < first + reach; ++position)
            {
                sum += weight(position) / total;
                const int rounded = static_cast<int>(std::lround(sum * One));
                // Behind the border the picture continues with its last position
                weights[std::clamp(position, 0, last) - start] += static_cast<short>(rounded - done);
                done = rounded;
            }
            filter.starts[i] = start;
        }
        return filter;
    }

    // Arranges a filter for the bytes of a row. Where positions consist of several channels, each byte needs those of its
    // own. Returns as many steps for each group of four bytes, one group behind the other.
    std::vector<ScaleStep> ArrangeSteps(const Filter& filter, UINT32 channels, size_t& stepCount)
    {
        const size_t size = filter.starts.size() * channels;
        std::vector<std::vector<ScaleStep>> groups((size + 3) / 4);
        for (UINT32 tap = 0; tap < filter.taps; tap += 2)
        {
            for (size_t i = 0; i < size; ++i)
            {
                const size_t position = i / channels;
                const UINT32 first = (filter.starts[position] + tap) * channels + static_cast<UINT32>(i % channels);
                const UINT32 second = first + channels;
                std::vector<ScaleStep>& steps = groups[i / 4];
                if (i % 4 == 0 || second >= steps.back().offset + sizeof(ScaleStep::places))
                {
                    steps.push_back({ .offset = first });
                    std::ranges::fill(steps.back().places, ScaleStep::Zero);
                }
                ScaleStep& step = steps.back();
                step.places[i % 4 * 4] = static_cast<BYTE>(first - step.offset);
                step.places[i % 4 * 4 + 2] = static_cast<BYTE>(second - step.offset);
                step.weights[i % 4 * 2] = filter.weights[position * filter.taps + tap];
                step.weights[i % 4 * 2 + 1] = filter.weights[position * filter.taps + tap + 1];
            }
        }

        stepCount = 0;
        for (const auto& steps : groups)
        {
            stepCount = std::max(stepCount, steps.size());
        }
        std::vector<ScaleStep> all;
        for (auto& steps : groups)
        {
            steps.resize(stepCount); // The additional ones have weights of 0
            all.insert(all.end(), steps.begin(), steps.end());
        }
        return all;
    }

    ColorConversion MakeColorConversion(ColorMatrix matrix, ColorRange range, ColorMatrix newMatrix)
    {
        // The original: R = Y + redV V, G = Y + greenU U + greenV V, B = Y + blueU U
        const auto [oldRed, oldBlue] = LumaWeightsOf(matrix);
        const double oldGreen = 1 - oldRed - oldBlue;
        const double redV = 2 * (1 - oldRed);
        const double blueU = 2 * (1 - oldBlue);
        const double greenU = -blueU * oldBlue / oldGreen;
        const double greenV = -redV * oldRed / oldGreen;

        // The result: Y' = red R + green G + blue B, U' = (B - Y') / (2 - 2 blue), V' = (R - Y') / (2 - 2 red)
        const auto [red, blue] = LumaWeightsOf(newMatrix);
        const double green = 1 - red - blue;
        const double yFromU = green * greenU + blue * blueU;
        const double yFromV = green * greenV + red * redV;

        // Limited range: Y from 16 to 235, U and V from 16 to 240. Full range: everything from 0 to 255
        const bool full = range == ColorRange::Full;
        const double lumaRange = full ? 255 : 219;
        const double chromaRange = full ? 255 : 224;
        const auto factor = [](double value, double oldRange, double newRange) {
            return static_cast<short>(std::lround(value * newRange / oldRange * One));
        };
        return {
            .black = static_cast<short>(full ? 0 : 16),
            .yFromY = factor(1, lumaRange, 219),
            .yFromU = factor(yFromU, chromaRange, 219),
            .yFromV = factor(yFromV, chromaRange, 219),
            .uFromU = factor((blueU - yFromU) / (2 - 2 * blue), chromaRange, 224),
            .uFromV = factor(-yFromV / (2 - 2 * blue), chromaRange, 224),
            .vFromU = factor(-yFromU / (2 - 2 * red), chromaRange, 224),
            .vFromV = factor((redV - yFromV) / (2 - 2 * red), chromaRange, 224),
        };
    }

    // The vector code multiplies with (a * b) / 32768. With values shifted by this and factors in units of 1/16384,
    // the results have ResultShift bits behind the point.
    constexpr int ValueShift = 7;
    constexpr int ResultShift = 6;
    constexpr short Half = 1 << (ResultShift - 1);
}

void PlaneScaler::Prepare(bool isChroma, UINT32 width, UINT32 height, UINT32 newWidth, UINT32 newHeight)
{
    m_rowFilter = MakeFilter(height, newHeight, 0.5, 1);
    // Chroma values belong to the left pixel of two: they lie at a quarter of their position, not in the middle
    const UINT32 channels = isChroma ? 2 : 1;
    m_steps = ArrangeSteps(MakeFilter(width, newWidth, isChroma ? 0.25 : 0.5, 2), channels, m_stepCount);
    m_blended.resize(static_cast<size_t>(width) * channels + Picture::Padding);
    m_scaled.resize(static_cast<size_t>(newWidth) * channels + Picture::Padding);
}

const BYTE* PlaneScaler::Row(const BYTE* plane, UINT32 stride, UINT32 row)
{
    const BYTE* pixels = plane + static_cast<size_t>(stride) * row;
    if (m_rowFilter.taps > 0)
    {
        Blend(plane + static_cast<size_t>(stride) * m_rowFilter.starts[row], stride,
            &m_rowFilter.weights[static_cast<size_t>(row) * m_rowFilter.taps]);
        pixels = m_blended.data();
    }
    if (!m_steps.empty())
    {
        ScaleRow(pixels);
        pixels = m_scaled.data();
    }
    return pixels;
}

void PlaneScaler::Blend(const BYTE* rows, UINT32 stride, const short* weights)
{
    const size_t width = m_blended.size() - Picture::Padding;
    for (size_t x = 0; x < width; x += 2 * VectorLength)
    {
        Words low = Repeat(Half);
        Words high = low;
        const BYTE* pixels = rows + x;
        for (UINT32 tap = 0; tap < m_rowFilter.taps; ++tap, pixels += stride)
        {
            const Words weight = Repeat(weights[tap]);
            low = Add(low, MultiplyRounded(ShiftLeft<ValueShift>(LoadBytes(pixels)), weight));
            high = Add(high, MultiplyRounded(ShiftLeft<ValueShift>(LoadBytes(pixels + VectorLength)), weight));
        }
        StoreBytes(&m_blended[x], ShiftRight<ResultShift>(low), ShiftRight<ResultShift>(high));
    }
}

void PlaneScaler::ScaleRow(const BYTE* row)
{
    BYTE* target = m_scaled.data();
    const size_t stepCount = m_stepCount;
    for (const ScaleStep *step = m_steps.data(), *end = step + m_steps.size(); step != end; target += 4)
    {
        Sums sums = NoSums();
        for (const ScaleStep* next = step + stepCount; step != next; ++step)
        {
            sums = AddProducts(sums, PickBytes(row + step->offset, step->places), Load(step->weights));
        }
        StoreTotals(target, sums);
    }
}

Converter::Converter(const Format& format) :
    m_format(format),
    m_lumaRow(format.width + Picture::Padding),
    m_chromaRow(format.width + Picture::Padding)
{
}

void Converter::Convert(const Picture& picture, BYTE* target, LONG pitch)
{
    if (picture.width != m_sourceWidth || picture.height != m_sourceHeight || picture.matrix != m_sourceMatrix ||
        picture.range != m_sourceRange)
    {
        Prepare(picture);
    }
    if (m_width < m_format.width || m_height < m_format.height)
    {
        PaintBlack(target, pitch);
    }

    BYTE* lumaTarget = target + static_cast<ptrdiff_t>(pitch) * m_top + m_left * (m_format.IsYuy2() ? 2 : 1);
    BYTE* chromaTarget = target + static_cast<ptrdiff_t>(pitch) * (m_format.height + m_top / 2) + m_left;
    const UINT32 rowsPerChroma = m_format.IsYuy2() ? 1 : 2;
    const BYTE* chroma = nullptr;
    const BYTE* newChroma = nullptr;
    for (UINT32 row = 0; row < m_height; ++row)
    {
        const BYTE* luma = m_lumaScaler.Row(picture.Luma(), picture.stride, row);
        const bool startsChroma = row % rowsPerChroma == 0;
        if (startsChroma)
        {
            chroma = m_chromaScaler.Row(picture.Chroma(), picture.stride, row / rowsPerChroma);
            newChroma = chroma;
            if (m_colors)
            {
                ConvertChroma(chroma, m_chromaRow.data());
                newChroma = m_chromaRow.data();
            }
        }
        if (m_colors)
        {
            ConvertLuma(luma, chroma, m_lumaRow.data());
            luma = m_lumaRow.data();
        }

        if (m_format.IsYuy2())
        {
            WriteYuy2(luma, newChroma, lumaTarget);
        }
        else
        {
            memcpy(lumaTarget, luma, m_width);
            if (startsChroma)
            {
                memcpy(chromaTarget, newChroma, m_width);
                chromaTarget += pitch;
            }
        }
        lumaTarget += pitch;
    }
}

void Converter::Prepare(const Picture& picture)
{
    // Even positions and sizes, because two pixels share their color
    const double scale = std::min(static_cast<double>(m_format.width) / picture.width,
        static_cast<double>(m_format.height) / picture.height);
    const auto fit = [scale](UINT32 size, UINT32 limit) {
        return std::clamp(2 * static_cast<UINT32>(std::lround(size * scale / 2)), 2u, limit);
    };
    m_width = fit(picture.width, m_format.width);
    m_height = fit(picture.height, m_format.height);
    m_left = (m_format.width - m_width) / 4 * 2;
    m_top = (m_format.height - m_height) / 4 * 2;

    m_lumaScaler.Prepare(false, picture.width, picture.height, m_width, m_height);
    m_chromaScaler.Prepare(true, picture.width / 2, picture.height / 2, m_width / 2,
        m_format.IsYuy2() ? m_height : m_height / 2);

    m_colors.reset();
    if (picture.matrix != m_format.Matrix() || picture.range != ColorRange::Limited)
    {
        m_colors = MakeColorConversion(picture.matrix, picture.range, m_format.Matrix());
    }

    m_sourceWidth = picture.width;
    m_sourceHeight = picture.height;
    m_sourceMatrix = picture.matrix;
    m_sourceRange = picture.range;
}

void Converter::PaintBlack(BYTE* target, LONG pitch) const
{
    constexpr BYTE Luma = 16;
    constexpr BYTE Chroma = 128;
    for (UINT32 row = 0; row < m_format.height; ++row, target += pitch)
    {
        if (m_format.IsYuy2())
        {
            std::fill_n(reinterpret_cast<UINT16*>(target), m_format.width, static_cast<UINT16>(Chroma << 8 | Luma));
        }
        else
        {
            memset(target, Luma, m_format.width);
        }
    }
    if (!m_format.IsYuy2())
    {
        for (UINT32 row = 0; row < m_format.height / 2; ++row, target += pitch)
        {
            memset(target, Chroma, m_format.width);
        }
    }
}

void Converter::ConvertLuma(const BYTE* luma, const BYTE* chroma, BYTE* target) const
{
    const Words black = Repeat(m_colors->black);
    const Words center = Repeat(128);
    const Words newBlack = Repeat((16 << ResultShift) + Half);
    const Words fromY = Repeat(m_colors->yFromY);
    const Words fromU = Repeat(m_colors->yFromU);
    const Words fromV = Repeat(m_colors->yFromV);
    for (UINT32 x = 0; x < m_width; x += 2 * VectorLength)
    {
        const WordPairs colors = LoadPairs(chroma + x);
        const Words u = MultiplyRounded(ShiftLeft<ValueShift>(Subtract(colors.first, center)), fromU);
        const Words v = MultiplyRounded(ShiftLeft<ValueShift>(Subtract(colors.second, center)), fromV);
        const Words shift = Add(Add(u, v), newBlack);
        const Words low = MultiplyRounded(ShiftLeft<ValueShift>(Subtract(LoadBytes(luma + x), black)), fromY);
        const Words high =
            MultiplyRounded(ShiftLeft<ValueShift>(Subtract(LoadBytes(luma + x + VectorLength), black)), fromY);
        StoreBytes(target + x, ShiftRight<ResultShift>(Add(low, DoubleLow(shift))),
            ShiftRight<ResultShift>(Add(high, DoubleHigh(shift))));
    }
}

void Converter::ConvertChroma(const BYTE* chroma, BYTE* target) const
{
    const Words center = Repeat(128);
    const Words newCenter = Repeat((128 << ResultShift) + Half);
    const auto mix = [&](Words u, short fromU, Words v, short fromV) {
        const Words sum = Add(MultiplyRounded(u, Repeat(fromU)), MultiplyRounded(v, Repeat(fromV)));
        return ShiftRight<ResultShift>(Add(sum, newCenter));
    };
    for (UINT32 x = 0; x < m_width; x += 2 * VectorLength)
    {
        const WordPairs colors = LoadPairs(chroma + x);
        const Words u = ShiftLeft<ValueShift>(Subtract(colors.first, center));
        const Words v = ShiftLeft<ValueShift>(Subtract(colors.second, center));
        StorePairs(target + x, { mix(u, m_colors->uFromU, v, m_colors->uFromV),
                                   mix(u, m_colors->vFromU, v, m_colors->vFromV) });
    }
}

void Converter::WriteYuy2(const BYTE* luma, const BYTE* chroma, BYTE* target) const
{
    UINT32 x = 0;
    for (; x + 2 * VectorLength <= m_width; x += 2 * VectorLength)
    {
        StoreInterleaved(target + static_cast<size_t>(x) * 2, luma + x, chroma + x);
    }
    for (; x < m_width; ++x)
    {
        target[static_cast<size_t>(x) * 2] = luma[x];
        target[static_cast<size_t>(x) * 2 + 1] = chroma[x];
    }
}
