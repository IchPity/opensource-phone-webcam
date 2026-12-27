# Virtual Camera

The Windows virtual camera (milestone 1). It currently shows a generated test pattern. See [NOTICE.md](NOTICE.md) for the origin of the code.

| Folder | Content |
|---|---|
| `VCamSampleSource` | Media source DLL, loaded by the Windows camera services |
| `VCamSample` | Small program that keeps the camera active while its window is open |

## Build

Needs Windows 11 and Visual Studio 2022 (or Build Tools) with the C++ workload. In a Developer PowerShell, in this folder:

```powershell
msbuild VCamSample.sln -t:Restore,Build -p:RestorePackagesConfig=true -p:Configuration=Release -p:Platform=x64
```

## Test

1. `.\register.ps1` (asks for administrator rights)
2. Start `C:\Program Files\OpenSourcePhoneWebcam\VCamSample.exe`
3. Open the Windows Camera app and select **OpenSource Phone Webcam**

To remove it again: `.\register.ps1 -Unregister`
