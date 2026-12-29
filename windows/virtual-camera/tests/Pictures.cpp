#include "pch.h"
#include "Pictures.h"

std::shared_ptr<Picture> PlainPicture(UINT32 width, UINT32 height, BYTE y, BYTE u, BYTE v, UINT32 stride)
{
    auto picture = std::make_shared<Picture>();
    picture->width = width;
    picture->height = height;
    picture->stride = stride == 0 ? width : stride;
    const size_t lumaSize = static_cast<size_t>(picture->stride) * height;
    picture->pixels.assign(lumaSize * 3 / 2 + Picture::Padding, y);
    for (size_t i = lumaSize; i < picture->pixels.size(); ++i)
    {
        const size_t column = (i - lumaSize) % picture->stride;
        picture->pixels[i] = column % 2 == 0 ? u : v;
    }
    return picture;
}

std::shared_ptr<Picture> NoisePicture(UINT32 width, UINT32 height, UINT32 seed, UINT32 stride)
{
    auto picture = PlainPicture(width, height, 0, 0, 0, stride);
    std::minstd_rand random(seed);
    for (BYTE& value : picture->pixels)
    {
        value = static_cast<BYTE>(random() >> 8);
    }
    return picture;
}
