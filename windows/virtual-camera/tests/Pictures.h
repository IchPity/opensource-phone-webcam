#pragma once

#include "../src/Formats.h"

// All of these are NV12 pictures like those from the Windows app

// The stride is the width if it is not given
std::shared_ptr<Picture> PlainPicture(UINT32 width, UINT32 height, BYTE y, BYTE u = 128, BYTE v = 128, UINT32 stride = 0);

// Random bytes, the same for the same seed. Also fills the gaps between the rows.
std::shared_ptr<Picture> NoisePicture(UINT32 width, UINT32 height, UINT32 seed, UINT32 stride = 0);
