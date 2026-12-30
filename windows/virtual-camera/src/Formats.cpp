#include "pch.h"
#include "Formats.h"

std::vector<Format> OfferedFormats()
{
    std::vector<Format> formats;
    // Old DirectShow programs understand only YUY2, everybody else prefers NV12
    for (const GUID& subtype : { MFVideoFormat_NV12, MFVideoFormat_YUY2 })
    {
        formats.push_back({ subtype, 1280, 720, 30 });
        formats.push_back({ subtype, 1920, 1080, 30 });
        formats.push_back({ subtype, 1280, 720, 60 });
        formats.push_back({ subtype, 1920, 1080, 60 });
        formats.push_back({ subtype, 640, 360, 30 });
        formats.push_back({ subtype, 640, 480, 30 });
    }
    return formats;
}

wil::com_ptr<IMFMediaType> CreateMediaType(const Format& format)
{
    wil::com_ptr<IMFMediaType> type;
    THROW_IF_FAILED(MFCreateMediaType(&type));
    THROW_IF_FAILED(type->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video));
    THROW_IF_FAILED(type->SetGUID(MF_MT_SUBTYPE, format.subtype));
    THROW_IF_FAILED(MFSetAttributeSize(type.get(), MF_MT_FRAME_SIZE, format.width, format.height));
    // DirectShow works with the time from frame to frame. For exactly 60 fps Windows rounds it up, so that the camera seems
    // too slow for programs that ask for 60. This is the smallest round number for which that does not happen.
    const bool isFast = format.rate == 60;
    THROW_IF_FAILED(
        MFSetAttributeRatio(type.get(), MF_MT_FRAME_RATE, isFast ? 12'003 : format.rate, isFast ? 200 : 1));
    THROW_IF_FAILED(MFSetAttributeRatio(type.get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1));
    THROW_IF_FAILED(type->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive));
    THROW_IF_FAILED(type->SetUINT32(MF_MT_ALL_SAMPLES_INDEPENDENT, TRUE));
    THROW_IF_FAILED(type->SetUINT32(MF_MT_FIXED_SIZE_SAMPLES, TRUE));
    THROW_IF_FAILED(type->SetUINT32(MF_MT_SAMPLE_SIZE, format.SampleSize()));
    THROW_IF_FAILED(type->SetUINT32(MF_MT_DEFAULT_STRIDE, format.Stride()));
    THROW_IF_FAILED(type->SetUINT32(MF_MT_AVG_BITRATE, format.SampleSize() * 8 * format.rate));

    const bool bt709 = format.Matrix() == ColorMatrix::Bt709;
    THROW_IF_FAILED(type->SetUINT32(MF_MT_YUV_MATRIX, bt709 ? MFVideoTransferMatrix_BT709 : MFVideoTransferMatrix_BT601));
    THROW_IF_FAILED(type->SetUINT32(MF_MT_VIDEO_NOMINAL_RANGE, MFNominalRange_16_235));
    THROW_IF_FAILED(type->SetUINT32(MF_MT_VIDEO_PRIMARIES, MFVideoPrimaries_BT709));
    THROW_IF_FAILED(type->SetUINT32(MF_MT_TRANSFER_FUNCTION, MFVideoTransFunc_709));
    THROW_IF_FAILED(type->SetUINT32(MF_MT_VIDEO_CHROMA_SITING,
        format.IsYuy2() ? MFVideoChromaSubsampling_Cosited : MFVideoChromaSubsampling_MPEG2));
    return type;
}

Format FindFormat(IMFMediaType* type)
{
    Format wanted{};
    UINT32 rate = 0;
    UINT32 rateDenominator = 0;
    THROW_IF_FAILED(type->GetGUID(MF_MT_SUBTYPE, &wanted.subtype));
    THROW_IF_FAILED(MFGetAttributeSize(type, MF_MT_FRAME_SIZE, &wanted.width, &wanted.height));
    THROW_IF_FAILED(MFGetAttributeRatio(type, MF_MT_FRAME_RATE, &rate, &rateDenominator));
    THROW_HR_IF(MF_E_INVALIDMEDIATYPE, rateDenominator == 0);
    wanted.rate = static_cast<UINT32>((UINT64{ rate } + rateDenominator / 2) / rateDenominator);

    const auto formats = OfferedFormats();
    const bool known = std::ranges::find(formats, wanted) != formats.end();
    THROW_HR_IF(MF_E_INVALIDMEDIATYPE, !known);
    return wanted;
}
