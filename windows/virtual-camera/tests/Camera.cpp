#include "pch.h"
#include "Camera.h"
#include "Test.h"

namespace
{
    std::unique_ptr<CameraLibrary> loadedLibrary;

    // The one next to this program. Windows itself loads the registered one with the same name into programs that use the
    // camera.
    std::filesystem::path LibraryFile()
    {
        return std::filesystem::path(wil::GetModuleFileNameW<std::wstring>()).replace_filename(L"PhoneWebcam.VirtualCamera.dll");
    }
}

const std::vector<Format> ExpectedFormats = {
    { MFVideoFormat_NV12, 1280, 720, 30 },
    { MFVideoFormat_NV12, 1920, 1080, 30 },
    { MFVideoFormat_NV12, 1280, 720, 60 },
    { MFVideoFormat_NV12, 1920, 1080, 60 },
    { MFVideoFormat_NV12, 640, 360, 30 },
    { MFVideoFormat_NV12, 640, 480, 30 },
    { MFVideoFormat_YUY2, 1280, 720, 30 },
    { MFVideoFormat_YUY2, 1920, 1080, 30 },
    { MFVideoFormat_YUY2, 1280, 720, 60 },
    { MFVideoFormat_YUY2, 1920, 1080, 60 },
    { MFVideoFormat_YUY2, 640, 360, 30 },
    { MFVideoFormat_YUY2, 640, 480, 30 },
};

std::string NameOf(const Format& format)
{
    return std::format("{} {}x{} at {} fps", format.IsYuy2() ? "YUY2" : "NV12", format.width, format.height, format.rate);
}

CameraLibrary::CameraLibrary() :
    m_module(THROW_LAST_ERROR_IF_NULL(LoadLibraryW(LibraryFile().c_str()))),
    m_getClassObject(THROW_LAST_ERROR_IF_NULL(GetProcAddressByFunctionDeclaration(m_module.get(), DllGetClassObject))),
    m_canUnloadNow(THROW_LAST_ERROR_IF_NULL(GetProcAddressByFunctionDeclaration(m_module.get(), DllCanUnloadNow)))
{
}

HRESULT CameraLibrary::GetClassObject(REFCLSID classId, REFIID iid, void** object) const
{
    return m_getClassObject(classId, iid, object);
}

HRESULT CameraLibrary::CanUnloadNow() const
{
    return m_canUnloadNow();
}

const CameraLibrary& Library()
{
    return *loadedLibrary;
}

void LoadLibraryForTest()
{
    loadedLibrary = std::make_unique<CameraLibrary>();
}

void UnloadLibraryAfterTest()
{
    // Media Foundation may still hold objects of the camera for a moment
    const double end = Now() + 2000;
    while (loadedLibrary->CanUnloadNow() != S_OK)
    {
        if (Now() > end)
        {
            loadedLibrary.release(); // Without the code of its objects this program would crash
            throw std::runtime_error("The test leaves objects of the camera behind.");
        }
        std::this_thread::sleep_for(std::chrono::milliseconds(1));
    }
    loadedLibrary.reset();
    CHECK(GetModuleHandleW(LibraryFile().c_str()) == nullptr);
}

wil::com_ptr<IMFActivate> CreateActivator(const std::wstring& pipe)
{
    wil::com_ptr<IClassFactory> factory;
    THROW_IF_FAILED(Library().GetClassObject(CameraClass, IID_PPV_ARGS(&factory)));
    wil::com_ptr<IMFActivate> activator;
    THROW_IF_FAILED(factory->CreateInstance(nullptr, IID_PPV_ARGS(&activator)));
    THROW_IF_FAILED(activator->SetString(PipeNameAttribute, pipe.c_str()));
    return activator;
}

BYTE Frame::Brightness(const Format& format) const
{
    return pixels[static_cast<size_t>(format.Stride()) * (format.height / 2) + format.Stride() / 2];
}

Frame CopyFrame(IMFSample* sample, const Format& format)
{
    Frame frame{ .arrival = Now() };
    THROW_IF_FAILED(sample->GetSampleTime(&frame.time));
    frame.age = (MFGetSystemTime() - frame.time) / 10'000.0;
    THROW_IF_FAILED(sample->GetSampleDuration(&frame.duration));

    DWORD count = 0;
    THROW_IF_FAILED(sample->GetBufferCount(&count));
    CHECK_EQUAL(1u, count);
    DWORD size = 0;
    THROW_IF_FAILED(sample->GetTotalLength(&size));
    CHECK_EQUAL(format.SampleSize(), size);

    wil::com_ptr<IMFMediaBuffer> buffer;
    THROW_IF_FAILED(sample->GetBufferByIndex(0, &buffer));
    const auto surface = buffer.query<IMF2DBuffer2>();
    BYTE* pixels = nullptr;
    LONG pitch = 0;
    BYTE* start = nullptr;
    DWORD length = 0;
    THROW_IF_FAILED(surface->Lock2DSize(MF2DBuffer_LockFlags_Read, &pixels, &pitch, &start, &length));
    const auto unlock = wil::scope_exit([&] { surface->Unlock2D(); });
    frame.pixels.resize(format.SampleSize());
    THROW_IF_FAILED(MFCopyImage(frame.pixels.data(), format.Stride(), pixels, pitch, format.Stride(),
        format.SampleSize() / format.Stride()));
    return frame;
}

Viewer::Viewer(const std::wstring& pipe, const Format& format) : Viewer(CreateActivator(pipe).get(), format)
{
}

Viewer::Viewer(IMFActivate* activator, const Format& format)
{
    wil::com_ptr<IMFMediaSource> source;
    THROW_IF_FAILED(activator->ActivateObject(IID_PPV_ARGS(&source)));
    THROW_IF_FAILED(MFCreateSourceReaderFromMediaSource(source.get(), nullptr, &m_reader));
    SetFormat(format);
}

void Viewer::SetFormat(const Format& format)
{
    const auto place = std::ranges::find(ExpectedFormats, format);
    THROW_HR_IF(E_INVALIDARG, place == ExpectedFormats.end());
    wil::com_ptr<IMFMediaType> type;
    THROW_IF_FAILED(m_reader->GetNativeMediaType(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM),
        static_cast<DWORD>(place - ExpectedFormats.begin()), &type));
    THROW_IF_FAILED(m_reader->SetCurrentMediaType(
        static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), nullptr, type.get()));
    m_format = format;
}

Frame Viewer::Read()
{
    wil::com_ptr<IMFSample> sample;
    while (!sample)
    {
        DWORD flags = 0;
        THROW_IF_FAILED(m_reader->ReadSample(
            static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), 0, nullptr, &flags, nullptr, &sample));
        CHECK((flags & (MF_SOURCE_READERF_ERROR | MF_SOURCE_READERF_ENDOFSTREAM)) == 0);
    }
    return CopyFrame(sample.get(), m_format);
}

Frame Viewer::ReadUntil(const std::function<bool(const Frame&)>& condition, double limit)
{
    const double end = Now() + limit;
    for (;;)
    {
        Frame frame = Read();
        if (condition(frame))
        {
            return frame;
        }
        CHECK(Now() < end);
    }
}

const Format& Viewer::CurrentFormat() const
{
    return m_format;
}

IMFSourceReader* Viewer::Reader() const
{
    return m_reader.get();
}
