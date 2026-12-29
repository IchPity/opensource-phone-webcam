#include "pch.h"
#include "FrameProtocol.h"

const char* FindViolation(const FrameHeader& header, UINT64 lastSequence) noexcept
{
    const auto isEvenBetween = [](UINT32 value, UINT32 lowest, UINT32 highest) {
        return value >= lowest && value <= highest && value % 2 == 0;
    };

    if (header.magic != 0x53465750) // "PWFS"
    {
        return "magic";
    }
    if (header.version != 1)
    {
        return "version";
    }
    if (header.size != sizeof(FrameHeader))
    {
        return "header size";
    }
    if (header.reserved != 0)
    {
        return "reserved field";
    }
    if (header.status == FrameStatus::NoNewerFrame || header.status == FrameStatus::NoPicture)
    {
        return header.pictureSize == 0 ? nullptr : "picture without a frame";
    }
    if (header.status != FrameStatus::Frame)
    {
        return "status";
    }
    if (header.sequence <= lastSequence)
    {
        return "sequence number";
    }
    if (header.format != 1)
    {
        return "format";
    }
    if (!isEvenBetween(header.width, 16, 3840) || !isEvenBetween(header.height, 16, 2160))
    {
        return "width or height";
    }
    if (header.stride < header.width || header.stride > 8192)
    {
        return "stride";
    }
    if (header.pictureSize != header.stride * header.height * 3 / 2)
    {
        return "picture size";
    }
    if (header.matrix != 1 && header.matrix != 2)
    {
        return "color matrix";
    }
    if (header.range != 1 && header.range != 2)
    {
        return "color range";
    }
    return nullptr;
}
