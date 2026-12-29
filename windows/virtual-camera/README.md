# Virtual Camera

The Media Foundation media source that Windows loads as the camera **OpenSource Phone Webcam**. It currently shows a generated test pattern. See [NOTICE.md](NOTICE.md) for the origin of the code.

## Build

Needs Windows 11 and Visual Studio 2022 (or Build Tools) with the C++ workload. In a Developer PowerShell, in this folder:

```powershell
msbuild PhoneWebcam.VirtualCamera.sln -t:Restore,Build -p:RestorePackagesConfig=true -p:Configuration=Release -p:Platform=x64
```

`-p:Platform=ARM64` builds for Windows on ARM. The result is `x64\Release\PhoneWebcam.VirtualCamera.dll` or `ARM64\Release\PhoneWebcam.VirtualCamera.dll`.

## Try it on this PC

In a PowerShell with administrator rights:

```powershell
powershell -ExecutionPolicy Bypass -File register.ps1
powershell -ExecutionPolicy Bypass -File register.ps1 -Unregister
```

The first command registers the DLL, the second one removes it again. In between, the tool creates the camera and looks at it through the camera service, as other programs do:

```powershell
x64\Release\PhoneWebcam.VirtualCamera.Tool.exe create
x64\Release\PhoneWebcam.VirtualCamera.Tool.exe watch --all
```
