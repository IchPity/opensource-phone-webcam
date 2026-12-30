#pragma once

// The examples of protocol/test-vectors/frame-pipe.json, which the Windows app is tested with too

struct Message
{
    std::string name;
    std::vector<BYTE> bytes;
    bool hasPicture = false; // A picture of pictureSize bytes follows
    UINT32 pictureSize = 0;
};

// The list is one of requests, responses and invalidResponses
std::vector<Message> ReadTestVectors(const wchar_t* list);
