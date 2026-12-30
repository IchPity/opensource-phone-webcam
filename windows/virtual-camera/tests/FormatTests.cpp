#include "pch.h"
#include "Camera.h"
#include "Pictures.h"
#include "PipeServer.h"
#include "Test.h"

namespace
{
    std::vector<wil::com_ptr<IMFMediaType>> OfferedTypes()
    {
        wil::com_ptr<IMFMediaSource> source;
        THROW_IF_FAILED(CreateActivator(PipeServer::UniqueName())->ActivateObject(IID_PPV_ARGS(&source)));
        const auto shutdown = wil::scope_exit([&] { source->Shutdown(); });
        wil::com_ptr<IMFPresentationDescriptor> presentation;
        THROW_IF_FAILED(source->CreatePresentationDescriptor(&presentation));
        BOOL isSelected = FALSE;
        wil::com_ptr<IMFStreamDescriptor> stream;
        THROW_IF_FAILED(presentation->GetStreamDescriptorByIndex(0, &isSelected, &stream));
        wil::com_ptr<IMFMediaTypeHandler> handler;
        THROW_IF_FAILED(stream->GetMediaTypeHandler(&handler));

        DWORD count = 0;
        THROW_IF_FAILED(handler->GetMediaTypeCount(&count));
        std::vector<wil::com_ptr<IMFMediaType>> types(count);
        for (DWORD i = 0; i < count; ++i)
        {
            THROW_IF_FAILED(handler->GetMediaTypeByIndex(i, &types[i]));
        }
        return types;
    }

    UINT32 Number(IMFMediaType* type, REFGUID key)
    {
        UINT32 value = 0;
        THROW_IF_FAILED(type->GetUINT32(key, &value));
        return value;
    }
}

TEST(formats, OffersAllFormatsWithCompleteDescription)
{
    const auto types = OfferedTypes();
    CHECK_EQUAL(ExpectedFormats.size(), types.size());
    for (size_t i = 0; i < types.size(); ++i)
    {
        IMFMediaType* type = types[i].get();
        const Format& format = ExpectedFormats[i];
        GUID major{};
        GUID subtype{};
        THROW_IF_FAILED(type->GetGUID(MF_MT_MAJOR_TYPE, &major));
        THROW_IF_FAILED(type->GetGUID(MF_MT_SUBTYPE, &subtype));
        CHECK(major == MFMediaType_Video);
        CHECK(subtype == format.subtype);

        UINT32 first = 0;
        UINT32 second = 0;
        THROW_IF_FAILED(MFGetAttributeSize(type, MF_MT_FRAME_SIZE, &first, &second));
        CHECK_EQUAL(format.width, first);
        CHECK_EQUAL(format.height, second);
        THROW_IF_FAILED(MFGetAttributeRatio(type, MF_MT_FRAME_RATE, &first, &second));
        CHECK_BETWEEN(format.rate, 1.0 * first / second, format.rate + 0.02);
        // DirectShow programs compute the interval like this, and the camera must not seem slower than they ask for
        UINT64 interval = 0;
        THROW_IF_FAILED(MFFrameRateToAverageTimePerFrame(first, second, &interval));
        CHECK(interval <= 10'000'000 / format.rate);
        THROW_IF_FAILED(MFGetAttributeRatio(type, MF_MT_PIXEL_ASPECT_RATIO, &first, &second));
        CHECK_EQUAL(1u, first);
        CHECK_EQUAL(1u, second);

        // Compared with what Windows itself computes for such a format
        LONG stride = 0;
        UINT32 size = 0;
        THROW_IF_FAILED(MFGetStrideForBitmapInfoHeader(subtype.Data1, format.width, &stride));
        THROW_IF_FAILED(MFCalculateImageSize(subtype, format.width, format.height, &size));
        CHECK_EQUAL(static_cast<UINT32>(stride), Number(type, MF_MT_DEFAULT_STRIDE));
        CHECK_EQUAL(size, Number(type, MF_MT_SAMPLE_SIZE));
        CHECK_EQUAL(size * 8 * format.rate, Number(type, MF_MT_AVG_BITRATE));

        CHECK_EQUAL(1u, Number(type, MF_MT_ALL_SAMPLES_INDEPENDENT));
        CHECK_EQUAL(1u, Number(type, MF_MT_FIXED_SIZE_SAMPLES));
        CHECK_EQUAL(UINT32{ MFVideoInterlace_Progressive }, Number(type, MF_MT_INTERLACE_MODE));
        CHECK_EQUAL(UINT32{ MFNominalRange_16_235 }, Number(type, MF_MT_VIDEO_NOMINAL_RANGE));
        CHECK_EQUAL(UINT32{ MFVideoPrimaries_BT709 }, Number(type, MF_MT_VIDEO_PRIMARIES));
        CHECK_EQUAL(UINT32{ MFVideoTransFunc_709 }, Number(type, MF_MT_TRANSFER_FUNCTION));
        const UINT32 matrix = format.height >= 720 ? MFVideoTransferMatrix_BT709 : MFVideoTransferMatrix_BT601;
        CHECK_EQUAL(matrix, Number(type, MF_MT_YUV_MATRIX));
    }
}

TEST(formats, DeliversEveryFormat)
{
    FakeApp app;
    Viewer viewer(app.Name());
    BYTE brightness = 40;
    for (const Format& format : ExpectedFormats)
    {
        app.Show(PlainPicture(1280, 720, brightness));
        viewer.SetFormat(format);
        const Frame frame = viewer.ReadUntil([&](const Frame& next) { return next.Brightness(format) == brightness; });
        CHECK_EQUAL(10'000'000 / format.rate, frame.duration);
        LONGLONG time = frame.time;
        for (int i = 0; i < 5; ++i)
        {
            const Frame next = viewer.Read();
            CHECK(next.time > time);
            time = next.time;
        }
        brightness += 10;
    }
    CHECK_EQUAL(std::string(), app.Complaint());
}
