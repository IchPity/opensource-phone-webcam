#pragma once

#include "Picture.h"

// A format that programs can choose for the camera
struct Format
{
    GUID subtype; // MFVideoFormat_NV12 or MFVideoFormat_YUY2
    UINT32 width;
    UINT32 height;
    UINT32 rate; // In frames per second

    bool operator==(const Format&) const = default;

    bool IsYuy2() const
    {
        return subtype == MFVideoFormat_YUY2;
    }

    // Bytes per row, for NV12 in both planes
    UINT32 Stride() const
    {
        return IsYuy2() ? width * 2 : width;
    }

    UINT32 SampleSize() const
    {
        return IsYuy2() ? Stride() * height : Stride() * height * 3 / 2;
    }

    // Time from one frame to the next in units of 100 nanoseconds
    LONGLONG Interval() const
    {
        return (10'000'000 + rate / 2) / rate;
    }

    // Programs that ignore the color attributes expect BT.709 for HD and BT.601 below. The range is always limited.
    ColorMatrix Matrix() const
    {
        return height >= 720 ? ColorMatrix::Bt709 : ColorMatrix::Bt601;
    }
};

// All formats, best first
std::vector<Format> OfferedFormats();

wil::com_ptr<IMFMediaType> CreateMediaType(const Format& format);

// Throws MF_E_INVALIDMEDIATYPE if the camera does not offer the type
Format FindFormat(IMFMediaType* type);
