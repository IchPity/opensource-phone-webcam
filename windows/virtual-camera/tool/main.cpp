// Creates the virtual camera and looks at it the way other programs do: through the camera service of Windows.
// Needs the registered DLL, see README.md.

#include <windows.h>

#include <conio.h>
#include <fcntl.h>
#include <io.h>
#include <mfapi.h>
#include <mferror.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <mfvirtualcamera.h>

#include <wil/com.h>
#include <wil/resource.h>
#include <wil/result.h>

#include <algorithm>
#include <atomic>
#include <chrono>
#include <format>
#include <fstream>
#include <iostream>
#include <string>
#include <thread>
#include <vector>

using namespace std::chrono_literals;
using Clock = std::chrono::steady_clock;

namespace
{
    constexpr wchar_t CameraName[] = L"OpenSource Phone Webcam";
    constexpr wchar_t SourceClass[] = L"{124d9465-cbc4-4f96-b4b9-20078afe19f4}";
    constexpr DWORD VideoStream = static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM);

    constexpr wchar_t Usage[] =
        LR"(Usage:
  create [seconds]
      Creates the camera. It exists until a key is pressed or the time is over.
  watch [seconds] [--format number | --all] [--picture file.bmp]
      Lists the cameras of this PC and the formats of ours, then measures the
      frames of one format, or of all formats one after the other. Saves the
      last frame if wanted.
)";

    template <typename... Values>
    void Print(std::wformat_string<Values...> text, Values&&... values)
    {
        std::wcout << std::format(text, std::forward<Values>(values)...) << std::endl;
    }

    double Milliseconds(Clock::duration duration)
    {
        return std::chrono::duration<double, std::milli>(duration).count();
    }

    // Media Foundation counts in steps of 100 ns
    double Milliseconds(LONGLONG duration)
    {
        return duration / 10'000.0;
    }

    void Create(std::chrono::seconds duration)
    {
        wil::com_ptr<IMFVirtualCamera> camera;
        THROW_IF_FAILED(MFCreateVirtualCamera(MFVirtualCameraType_SoftwareCameraSource, MFVirtualCameraLifetime_Session,
            MFVirtualCameraAccess_CurrentUser, CameraName, SourceClass, nullptr, 0, &camera));
        THROW_IF_FAILED(camera->Start(nullptr));

        Print(L"The camera exists for {} seconds or until a key is pressed.", duration.count());
        const auto end = Clock::now() + duration;
        while (Clock::now() < end && !_kbhit())
        {
            std::this_thread::sleep_for(100ms);
        }

        THROW_IF_FAILED(camera->Remove());
        Print(L"The camera is removed.");
    }

    struct Format
    {
        GUID subtype{};
        UINT32 width = 0;
        UINT32 height = 0;
        UINT32 rateNumerator = 0;
        UINT32 rateDenominator = 1;

        std::wstring Text() const
        {
            const char* code = reinterpret_cast<const char*>(&subtype.Data1);
            const std::wstring name = subtype == MFVideoFormat_RGB32 ? L"RGB32" : std::wstring(code, code + 4);
            return std::format(L"{} {}x{} at {:g} fps", name, width, height, Rate());
        }

        double Rate() const
        {
            return static_cast<double>(rateNumerator) / rateDenominator;
        }
    };

    Format Describe(IMFMediaType* type)
    {
        Format format;
        THROW_IF_FAILED(type->GetGUID(MF_MT_SUBTYPE, &format.subtype));
        THROW_IF_FAILED(MFGetAttributeSize(type, MF_MT_FRAME_SIZE, &format.width, &format.height));
        THROW_IF_FAILED(MFGetAttributeRatio(type, MF_MT_FRAME_RATE, &format.rateNumerator, &format.rateDenominator));
        return format;
    }

    // Prints all cameras and returns ours
    wil::com_ptr<IMFActivate> FindCamera()
    {
        wil::com_ptr<IMFAttributes> filter;
        THROW_IF_FAILED(MFCreateAttributes(&filter, 1));
        THROW_IF_FAILED(filter->SetGUID(
            MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE, MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID));

        wil::unique_cotaskmem_array_ptr<wil::com_ptr<IMFActivate>> cameras;
        THROW_IF_FAILED(MFEnumDeviceSources(filter.get(), reinterpret_cast<IMFActivate***>(cameras.put()),
            cameras.size_address<UINT32>()));

        wil::com_ptr<IMFActivate> ours;
        Print(L"Cameras on this PC: {}", cameras.size());
        for (const auto& camera : cameras)
        {
            wil::unique_cotaskmem_string name;
            UINT32 length = 0;
            THROW_IF_FAILED(camera->GetAllocatedString(MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME, &name, &length));
            Print(L"  {}", name.get());
            if (std::wstring_view(name.get()).starts_with(CameraName))
            {
                ours = camera;
            }
        }
        return ours;
    }

    // Ends the program if the camera delivers nothing for ten seconds, because reading a sample cannot be interrupted
    class Watchdog
    {
    public:
        void Feed()
        {
            m_fed = Clock::now();
        }

    private:
        std::atomic<Clock::time_point> m_fed = Clock::now();
        std::jthread m_thread{ [this](std::stop_token stop) {
            while (!stop.stop_requested())
            {
                if (Clock::now() - m_fed.load() > 10s)
                {
                    Print(L"FAILED: the camera delivers no frames.");
                    ExitProcess(1);
                }
                std::this_thread::sleep_for(50ms);
            }
        } };
    };

    // Saves a top-down RGB32 frame
    void SavePicture(IMFSample* sample, UINT32 width, UINT32 height, const std::wstring& path)
    {
        wil::com_ptr<IMFMediaBuffer> buffer;
        THROW_IF_FAILED(sample->ConvertToContiguousBuffer(&buffer));
        BYTE* pixels = nullptr;
        DWORD length = 0;
        THROW_IF_FAILED(buffer->Lock(&pixels, nullptr, &length));
        const auto unlock = wil::scope_exit([&] { buffer->Unlock(); });
        THROW_HR_IF(E_UNEXPECTED, length < width * height * 4);

        const BITMAPINFOHEADER info{ .biSize = sizeof(info), .biWidth = static_cast<LONG>(width),
            .biHeight = -static_cast<LONG>(height), .biPlanes = 1, .biBitCount = 32, .biSizeImage = length };
        const BITMAPFILEHEADER header{ .bfType = 0x4D42, .bfSize = sizeof(header) + sizeof(info) + length,
            .bfOffBits = sizeof(header) + sizeof(info) };

        std::ofstream file(path, std::ios::binary);
        file.write(reinterpret_cast<const char*>(&header), sizeof(header));
        file.write(reinterpret_cast<const char*>(&info), sizeof(info));
        file.write(reinterpret_cast<const char*>(pixels), length);
        THROW_HR_IF(E_FAIL, !file);
    }

    // Reads frames for the given time. Returns whether the camera keeps its promises: the rate of the format, in the right
    // order and without delay. Leaves out the first second, because the camera service collects frames for a program that
    // is still starting and does not read yet, and later hands them out all at once.
    bool Measure(IMFSourceReader* reader, IMFMediaType* type, std::chrono::seconds duration)
    {
        const Format format = Describe(type);
        const auto start = Clock::now();
        THROW_IF_FAILED(reader->SetCurrentMediaType(VideoStream, nullptr, type));

        Watchdog watchdog;
        Clock::time_point firstArrival;
        std::vector<LONGLONG> times; // When the camera handed out each frame
        std::vector<LONGLONG> ages;  // How long ago that was when the frame arrived here
        while (firstArrival == Clock::time_point() || Clock::now() < firstArrival + 1s + duration)
        {
            DWORD flags = 0;
            LONGLONG time = 0;
            wil::com_ptr<IMFSample> sample;
            THROW_IF_FAILED(reader->ReadSample(VideoStream, 0, nullptr, &flags, &time, &sample));
            if (sample)
            {
                watchdog.Feed();
                const auto arrival = Clock::now();
                firstArrival = firstArrival == Clock::time_point() ? arrival : firstArrival;
                if (arrival >= firstArrival + 1s)
                {
                    times.push_back(time);
                    ages.push_back(MFGetSystemTime() - time);
                }
            }
        }

        THROW_HR_IF(E_FAIL, times.size() < 2);
        LONGLONG shortest = MAXLONGLONG;
        LONGLONG longest = MINLONGLONG;
        for (size_t i = 1; i < times.size(); ++i)
        {
            shortest = std::min(shortest, times[i] - times[i - 1]);
            longest = std::max(longest, times[i] - times[i - 1]);
        }
        std::ranges::sort(ages);
        const LONGLONG usualAge = ages[ages.size() / 2];
        const double rate = 1000.0 * (times.size() - 1) / Milliseconds(times.back() - times.front());
        const bool good =
            shortest > 0 && rate > 0.9 * format.Rate() && rate < 1.1 * format.Rate() && Milliseconds(usualAge) < 50;
        Print(L"{}: first frame after {:.0f} ms, then {:.1f} fps, {:.0f} to {:.0f} ms apart, usually {:.0f} ms old, at most {:.0f} ms{}",
            format.Text(), Milliseconds(firstArrival - start), rate, Milliseconds(shortest), Milliseconds(longest),
            Milliseconds(usualAge), Milliseconds(ages.back()), good ? L"" : L"  <- not as promised");
        return good;
    }

    void TakePicture(IMFSourceReader* reader, const std::wstring& path)
    {
        wil::com_ptr<IMFMediaType> type;
        THROW_IF_FAILED(MFCreateMediaType(&type));
        THROW_IF_FAILED(type->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video));
        THROW_IF_FAILED(type->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_RGB32));
        THROW_IF_FAILED(reader->SetCurrentMediaType(VideoStream, nullptr, type.get()));
        type.reset();
        THROW_IF_FAILED(reader->GetCurrentMediaType(VideoStream, &type));
        const Format format = Describe(type.get());

        Watchdog watchdog;
        wil::com_ptr<IMFSample> sample;
        while (!sample)
        {
            DWORD flags = 0;
            THROW_IF_FAILED(reader->ReadSample(VideoStream, 0, nullptr, &flags, nullptr, &sample));
        }
        SavePicture(sample.get(), format.width, format.height, path);
        Print(L"Saved {}.", path);
    }

    bool Watch(std::chrono::seconds duration, DWORD wantedFormat, bool allFormats, const std::wstring& picture)
    {
        const auto camera = FindCamera();
        if (!camera)
        {
            Print(L"FAILED: {} is not among them.", CameraName);
            return false;
        }

        wil::com_ptr<IMFMediaSource> source;
        THROW_IF_FAILED(camera->ActivateObject(IID_PPV_ARGS(&source)));
        wil::com_ptr<IMFAttributes> attributes;
        THROW_IF_FAILED(MFCreateAttributes(&attributes, 1));
        THROW_IF_FAILED(attributes->SetUINT32(MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING, TRUE));
        wil::com_ptr<IMFSourceReader> reader;
        THROW_IF_FAILED(MFCreateSourceReaderFromMediaSource(source.get(), attributes.get(), &reader));

        std::vector<wil::com_ptr<IMFMediaType>> types;
        for (wil::com_ptr<IMFMediaType> type;
            SUCCEEDED(reader->GetNativeMediaType(VideoStream, static_cast<DWORD>(types.size()), &type));)
        {
            Print(L"  {:2}  {}", types.size(), Describe(type.get()).Text());
            types.push_back(std::move(type));
        }
        if (wantedFormat >= types.size())
        {
            Print(L"FAILED: there is no format {}.", wantedFormat);
            return false;
        }

        bool good = true;
        for (DWORD i = 0; i < types.size(); ++i)
        {
            if (allFormats || i == wantedFormat)
            {
                good = Measure(reader.get(), types[i].get(), duration) && good;
            }
        }

        if (!picture.empty())
        {
            TakePicture(reader.get(), picture);
        }
        return good;
    }
}

int wmain(int count, wchar_t* values[])
try
{
    _setmode(_fileno(stdout), _O_U8TEXT);
    const std::vector<std::wstring> arguments(values + 1, values + count);
    const std::wstring command = arguments.empty() ? L"" : arguments[0];

    std::chrono::seconds duration = command == L"create" ? 24h : 5s;
    DWORD format = 0;
    bool allFormats = false;
    std::wstring picture;
    for (size_t i = 1; i < arguments.size(); ++i)
    {
        const bool hasValue = i + 1 < arguments.size();
        if (arguments[i] == L"--all")
        {
            allFormats = true;
        }
        else if (arguments[i] == L"--format" && hasValue)
        {
            format = std::stoul(arguments[++i]);
        }
        else if (arguments[i] == L"--picture" && hasValue)
        {
            picture = arguments[++i];
        }
        else
        {
            duration = std::chrono::seconds(std::stoul(arguments[i]));
        }
    }

    const auto com = wil::CoInitializeEx(COINIT_MULTITHREADED);
    THROW_IF_FAILED(MFStartup(MF_VERSION));
    const auto shutdown = wil::scope_exit([] { MFShutdown(); });
    if (command == L"create")
    {
        Create(duration);
        return 0;
    }
    if (command == L"watch")
    {
        return Watch(duration, format, allFormats, picture) ? 0 : 1;
    }
    std::wcout << Usage;
    return 2;
}
catch (const wil::ResultException& error)
{
    wchar_t text[2048];
    wil::GetFailureLogString(text, ARRAYSIZE(text), error.GetFailureInfo());
    std::wcout << L"FAILED: " << text << std::endl;
    return 1;
}
catch (const std::exception&)
{
    std::wcout << Usage;
    return 2;
}
