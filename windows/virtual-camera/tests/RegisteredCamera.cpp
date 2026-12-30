#include "pch.h"
#include "RegisteredCamera.h"
#include "Camera.h"
#include "Test.h"

namespace
{
    constexpr wchar_t CameraName[] = L"OpenSource Phone Webcam";

    std::wstring ClassIdText()
    {
        wil::unique_cotaskmem_string text;
        THROW_IF_FAILED(StringFromCLSID(CameraClass, &text));
        return text.get();
    }
}

bool IsCameraRegistered()
{
    wil::unique_hkey key;
    const std::wstring path = LR"(SOFTWARE\Classes\CLSID\)" + ClassIdText();
    return RegOpenKeyExW(HKEY_LOCAL_MACHINE, path.c_str(), 0, KEY_READ, &key) == ERROR_SUCCESS;
}

wil::com_ptr<IMFActivate> FindCamera()
{
    wil::com_ptr<IMFAttributes> filter;
    THROW_IF_FAILED(MFCreateAttributes(&filter, 1));
    THROW_IF_FAILED(filter->SetGUID(MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE, MF_DEVSOURCE_ATTRIBUTE_SOURCE_TYPE_VIDCAP_GUID));
    wil::unique_cotaskmem_array_ptr<wil::com_ptr<IMFActivate>> cameras;
    THROW_IF_FAILED(MFEnumDeviceSources(
        filter.get(), reinterpret_cast<IMFActivate***>(cameras.put()), cameras.size_address<UINT32>()));
    for (const auto& camera : cameras)
    {
        wil::unique_cotaskmem_string name;
        UINT32 length = 0;
        THROW_IF_FAILED(camera->GetAllocatedString(MF_DEVSOURCE_ATTRIBUTE_FRIENDLY_NAME, &name, &length));
        if (std::wstring_view(name.get()).starts_with(CameraName))
        {
            return camera;
        }
    }
    return nullptr;
}

RegisteredCamera::RegisteredCamera(const std::function<void(IMFAttributes*)>& setAttributes)
{
    THROW_IF_FAILED(MFCreateVirtualCamera(MFVirtualCameraType_SoftwareCameraSource, MFVirtualCameraLifetime_Session,
        MFVirtualCameraAccess_CurrentUser, CameraName, ClassIdText().c_str(), nullptr, 0, &m_camera));
    if (setAttributes)
    {
        setAttributes(m_camera.get());
    }
    THROW_IF_FAILED(m_camera->Start(nullptr));
}

RegisteredCamera::~RegisteredCamera()
{
    LOG_IF_FAILED(m_camera->Remove());
}

wil::com_ptr<IMFActivate> RegisteredCamera::Find() const
{
    const auto camera = FindCamera();
    CHECK(camera != nullptr);
    return camera;
}

std::wstring SessionPipe()
{
    DWORD session = 0;
    THROW_IF_WIN32_BOOL_FALSE(ProcessIdToSessionId(GetCurrentProcessId(), &session));
    return std::format(LR"(\\.\pipe\OpenSourcePhoneWebcam.Frames.v1.{})", session);
}
