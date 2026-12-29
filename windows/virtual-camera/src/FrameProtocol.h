#pragma once

// The messages of protocol/FRAME-PIPE.md. All numbers are little-endian, like the processors Windows 11 runs on.

struct FrameRequest
{
    UINT32 magic = 0x51465750; // "PWFQ"
    UINT16 version = 1;
    UINT16 size = 24;
    UINT64 lastSequence = 0;
    UINT32 longestWait = 0; // In milliseconds
    UINT32 flags = 1;       // A program is using the camera. The pipe is only open while this is true
};
static_assert(sizeof(FrameRequest) == 24);

enum class FrameStatus : UINT32
{
    Frame = 0,
    NoNewerFrame = 1,
    NoPicture = 2,
};

struct FrameHeader
{
    UINT32 magic;
    UINT16 version;
    UINT16 size;
    FrameStatus status;
    UINT32 pictureSize;
    UINT64 sequence;
    INT64 captureTime;
    UINT32 format;
    UINT32 width;
    UINT32 height;
    UINT32 stride;
    UINT32 matrix;
    UINT32 range;
    UINT64 reserved;
};
static_assert(sizeof(FrameHeader) == 64);

// Checks everything the app sent before it is used. Returns what is wrong, or nullptr.
const char* FindViolation(const FrameHeader& header, UINT64 lastSequence) noexcept;
