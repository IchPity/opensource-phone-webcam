#include "pch.h"
#include "TestVectors.h"

namespace
{
    using namespace winrt::Windows::Data::Json;

    // Looks in all folders above this program
    JsonObject ReadFile()
    {
        wchar_t program[MAX_PATH];
        THROW_LAST_ERROR_IF(GetModuleFileNameW(nullptr, program, ARRAYSIZE(program)) == 0);
        for (std::filesystem::path folder = program; folder.has_relative_path(); folder = folder.parent_path())
        {
            std::ifstream file(folder / "protocol/test-vectors/frame-pipe.json");
            if (file)
            {
                const std::string text{ std::istreambuf_iterator<char>(file), {} };
                return JsonObject::Parse(winrt::to_hstring(text));
            }
        }
        throw std::runtime_error("There is no protocol/test-vectors/frame-pipe.json in any folder above this program.");
    }

    std::vector<BYTE> ParseHex(const std::string& text)
    {
        std::vector<BYTE> bytes;
        for (size_t i = 0; i < text.size(); i += 2)
        {
            bytes.push_back(static_cast<BYTE>(std::stoul(text.substr(i, 2), nullptr, 16)));
        }
        return bytes;
    }
}

std::vector<Message> ReadTestVectors(const wchar_t* list)
{
    std::vector<Message> messages;
    for (const IJsonValue& value : ReadFile().GetNamedArray(list))
    {
        const JsonObject object = value.GetObject();
        messages.push_back({
            .name = winrt::to_string(object.GetNamedString(L"why", object.GetNamedString(L"hex"))),
            .bytes = ParseHex(winrt::to_string(object.GetNamedString(L"hex"))),
            .hasPicture = object.GetNamedNumber(L"payloadSize", 0) > 0,
            .pictureSize = static_cast<UINT32>(object.GetNamedNumber(L"payloadSize", 0)),
        });
    }
    return messages;
}
