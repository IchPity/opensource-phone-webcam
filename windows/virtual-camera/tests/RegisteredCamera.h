#pragma once

// Whether Windows knows the DLL, see register.ps1
bool IsCameraRegistered();

// Finds the camera in the list of all cameras. Returns nothing if it is not there.
wil::com_ptr<IMFActivate> FindCamera();

// The camera as every program sees it, while this object exists
class RegisteredCamera
{
public:
    // The attributes are those that the media source gets in the camera service
    explicit RegisteredCamera(const std::function<void(IMFAttributes*)>& setAttributes = {});
    ~RegisteredCamera();

    wil::com_ptr<IMFActivate> Find() const;

private:
    wil::com_ptr<IMFVirtualCamera> m_camera;
};

// Name of the pipe on which the Windows app of this session offers its pictures
std::wstring SessionPipe();
