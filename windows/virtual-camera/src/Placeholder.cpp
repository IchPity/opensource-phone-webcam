#include "pch.h"
#include "Placeholder.h"

namespace
{
    // The dark colors of assets/README.md
    constexpr UINT32 Background = 0x0D1415;
    constexpr UINT32 Text = 0xE3ECED;
    constexpr UINT32 QuietText = 0xA6B8BB;
    constexpr UINT32 Accent = 0x6FD0DC;

    // The camera service does not know the language of the user, so the picture speaks both
    constexpr wchar_t Name[] = L"OpenSource Phone Webcam";
    constexpr wchar_t Explanation[] = L"No picture from the phone  \u00B7  Kein Bild vom Handy";

    // Everything is laid out for this size and enlarged from there
    constexpr float Width = 640;
    constexpr float Height = 360;

    wil::com_ptr<ID2D1SolidColorBrush> CreateBrush(ID2D1RenderTarget* canvas, UINT32 color)
    {
        wil::com_ptr<ID2D1SolidColorBrush> brush;
        THROW_IF_FAILED(canvas->CreateSolidColorBrush(D2D1::ColorF(color), &brush));
        return brush;
    }

    // A phone whose screen shows a crossed out camera
    void DrawSymbol(ID2D1Factory* factory, ID2D1RenderTarget* canvas)
    {
        const auto accent = CreateBrush(canvas, Accent);
        const auto text = CreateBrush(canvas, Text);
        const auto background = CreateBrush(canvas, Background);

        canvas->DrawRoundedRectangle({ { 278, 48, 362, 204 }, 15, 15 }, accent.get(), 6);
        canvas->FillRoundedRectangle({ { 308, 186, 332, 190 }, 2, 2 }, accent.get());

        canvas->FillRoundedRectangle({ { 298, 109, 328, 135 }, 5, 5 }, text.get());
        wil::com_ptr<ID2D1PathGeometry> lens;
        THROW_IF_FAILED(factory->CreatePathGeometry(&lens));
        wil::com_ptr<ID2D1GeometrySink> sink;
        THROW_IF_FAILED(lens->Open(&sink));
        sink->BeginFigure({ 331, 119 }, D2D1_FIGURE_BEGIN_FILLED);
        sink->AddLine({ 342, 112 });
        sink->AddLine({ 342, 132 });
        sink->AddLine({ 331, 125 });
        sink->EndFigure(D2D1_FIGURE_END_CLOSED);
        THROW_IF_FAILED(sink->Close());
        canvas->FillGeometry(lens.get(), text.get());

        wil::com_ptr<ID2D1StrokeStyle> round;
        THROW_IF_FAILED(factory->CreateStrokeStyle(
            D2D1::StrokeStyleProperties(D2D1_CAP_STYLE_ROUND, D2D1_CAP_STYLE_ROUND), nullptr, 0, &round));
        canvas->DrawLine({ 299, 143 }, { 341, 101 }, background.get(), 11, round.get());
        canvas->DrawLine({ 299, 143 }, { 341, 101 }, text.get(), 4, round.get());
    }

    void DrawLineOfText(IDWriteFactory* fonts, ID2D1RenderTarget* canvas, std::wstring_view text, float top, float size,
        DWRITE_FONT_WEIGHT weight, UINT32 color)
    {
        wil::com_ptr<IDWriteTextFormat> format;
        THROW_IF_FAILED(fonts->CreateTextFormat(
            L"Segoe UI", nullptr, weight, DWRITE_FONT_STYLE_NORMAL, DWRITE_FONT_STRETCH_NORMAL, size, L"", &format));
        THROW_IF_FAILED(format->SetTextAlignment(DWRITE_TEXT_ALIGNMENT_CENTER));
        const auto brush = CreateBrush(canvas, color);
        canvas->DrawText(
            text.data(), static_cast<UINT32>(text.size()), format.get(), { 0, top, Width, Height }, brush.get());
    }

    // Draws into rows of 32-bit RGB pixels
    void Draw(std::vector<UINT32>& pixels, UINT32 width, UINT32 height)
    {
        const auto com = wil::CoInitializeEx(COINIT_MULTITHREADED);
        const auto images = wil::CoCreateInstance<IWICImagingFactory>(CLSID_WICImagingFactory);
        wil::com_ptr<IWICBitmap> bitmap;
        THROW_IF_FAILED(images->CreateBitmap(
            width, height, GUID_WICPixelFormat32bppPBGRA, WICBitmapCacheOnLoad, &bitmap));

        wil::com_ptr<ID2D1Factory> factory;
        THROW_IF_FAILED(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, factory.put()));
        wil::com_ptr<IDWriteFactory> fonts;
        THROW_IF_FAILED(DWriteCreateFactory(DWRITE_FACTORY_TYPE_ISOLATED, __uuidof(IDWriteFactory), fonts.put_unknown()));
        wil::com_ptr<ID2D1RenderTarget> canvas;
        THROW_IF_FAILED(factory->CreateWicBitmapRenderTarget(bitmap.get(), D2D1::RenderTargetProperties(), &canvas));

        const float scale = std::min(width / Width, height / Height);
        canvas->BeginDraw();
        canvas->Clear(D2D1::ColorF(Background));
        canvas->SetTransform(D2D1::Matrix3x2F::Scale(scale, scale) *
            D2D1::Matrix3x2F::Translation((width - Width * scale) / 2, (height - Height * scale) / 2));
        canvas->SetTextAntialiasMode(D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE);
        DrawSymbol(factory.get(), canvas.get());
        DrawLineOfText(fonts.get(), canvas.get(), Name, 224, 28, DWRITE_FONT_WEIGHT_SEMI_BOLD, Text);
        DrawLineOfText(fonts.get(), canvas.get(), Explanation, 270, 17, DWRITE_FONT_WEIGHT_NORMAL, QuietText);
        THROW_IF_FAILED(canvas->EndDraw());

        const UINT32 stride = width * sizeof(UINT32);
        THROW_IF_FAILED(bitmap->CopyPixels(nullptr, stride, stride * height, reinterpret_cast<BYTE*>(pixels.data())));
    }

    struct Color
    {
        double red = 0;
        double green = 0;
        double blue = 0;
    };

    Color ColorOf(UINT32 pixel)
    {
        return { ((pixel >> 16) & 0xFF) / 255.0, ((pixel >> 8) & 0xFF) / 255.0, (pixel & 0xFF) / 255.0 };
    }

    Picture ToNv12(const std::vector<UINT32>& pixels, UINT32 width, UINT32 height, ColorMatrix matrix)
    {
        Picture picture{ .width = width, .height = height, .stride = width, .matrix = matrix };
        picture.pixels.resize(static_cast<size_t>(width) * height * 3 / 2 + Picture::Padding);
        BYTE* luma = picture.pixels.data();
        BYTE* chroma = luma + static_cast<size_t>(width) * height;

        const auto [red, blue] = LumaWeightsOf(matrix);
        const double green = 1 - red - blue;
        for (UINT32 y = 0; y < height; ++y)
        {
            for (UINT32 x = 0; x < width; ++x)
            {
                const Color color = ColorOf(pixels[static_cast<size_t>(y) * width + x]);
                const double value = red * color.red + green * color.green + blue * color.blue;
                *luma++ = static_cast<BYTE>(std::lround(16 + 219 * value));
            }
        }
        for (UINT32 y = 0; y < height; y += 2)
        {
            for (UINT32 x = 0; x < width; x += 2)
            {
                Color mean;
                const size_t corner = static_cast<size_t>(y) * width + x;
                for (const size_t pixel : { corner, corner + 1, corner + width, corner + width + 1 })
                {
                    const Color color = ColorOf(pixels[pixel]);
                    mean.red += color.red / 4;
                    mean.green += color.green / 4;
                    mean.blue += color.blue / 4;
                }
                const double value = red * mean.red + green * mean.green + blue * mean.blue;
                *chroma++ = static_cast<BYTE>(std::lround(128 + 224 * (mean.blue - value) / (2 - 2 * blue)));
                *chroma++ = static_cast<BYTE>(std::lround(128 + 224 * (mean.red - value) / (2 - 2 * red)));
            }
        }
        return picture;
    }
}

Picture DrawPlaceholder(const Format& format)
{
    std::vector<UINT32> pixels(static_cast<size_t>(format.width) * format.height, Background);
    try
    {
        Draw(pixels, format.width, format.height);
    }
    catch (...)
    {
        LOG_CAUGHT_EXCEPTION(); // An empty background is better than no camera
    }
    return ToNv12(pixels, format.width, format.height, format.Matrix());
}
