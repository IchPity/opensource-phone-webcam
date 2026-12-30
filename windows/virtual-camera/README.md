# Virtual Camera

The DLL that Windows loads as the camera **OpenSource Phone Webcam**. It gets the pictures of the phone from the desktop app and gives them to any program that uses a camera: Teams, Zoom, browsers, OBS and so on. While there are none, it shows a still picture with a phone on it.

The desktop app creates the camera. The installer only registers the DLL.

## Build

Needs Windows 11 and Visual Studio 2022 (or its Build Tools) with the C++ workload. In a Developer PowerShell, in this folder:

```powershell
msbuild PhoneWebcam.VirtualCamera.sln -t:Restore,Build -p:RestorePackagesConfig=true -p:Configuration=Release -p:Platform=x64
```

The results are in `x64\Release`.

`-p:Platform=ARM64` builds for Windows on ARM and needs the C++ build tools for ARM64 and ARM64EC. There the camera service is an ARM64 program, but the desktop app is an x64 program, and Windows loads the DLL into both. So this DLL is an [ARM64X file](https://learn.microsoft.com/windows/arm/arm64x-pe), which contains the code for both.

## Test

```powershell
x64\Release\PhoneWebcam.VirtualCamera.Tests.exe
```

This takes about a minute, needs no administrator rights and changes nothing on the PC. The tests load the DLL themselves and play the desktop app, well-behaved and otherwise. Names of groups run only those, `--list` shows all of them.

Two groups need more and only run by name:

| Group | What it tests | How to run it |
|---|---|---|
| `service` | Pictures through the camera service of Windows | `test-camera-service.ps1` as administrator. Registers the DLL and removes it again |
| `app` | The way from the phone to the program | While the desktop app shows pictures of the [simulator](../app/src/PhoneWebcam.Simulator) |

GitHub runs the first command for every change, on x64 and ARM64.

## Try it with other programs

As administrator, `register.ps1` registers the DLL on this PC and `register.ps1 -Unregister` removes it again. In between, the desktop app or this tool creates the camera:

```powershell
x64\Release\PhoneWebcam.VirtualCamera.Tool.exe create
```

In another window, `PhoneWebcam.VirtualCamera.Tool.exe watch --all` opens the camera like any other program and measures every format.

## How it works

Windows runs the DLL in its camera service. This service has its own account, session and network rules, so the pictures come through a named pipe. [FRAME-PIPE.md](../../protocol/FRAME-PIPE.md) describes it.

| File | Task |
|---|---|
| `Module`, `Activator` | What Windows calls first: class factory and activation object |
| `MediaSource`, `MediaStream` | The camera and its only stream, as Media Foundation wants them |
| `SamplePump` | Answers each request for a picture on time, on a thread of its own |
| `FrameClient`, `FrameProtocol` | Fetches pictures from the app on another thread, and checks everything that arrives |
| `Converter`, `Simd.h` | Scales and converts them to the format of the program |
| `Placeholder` | Draws the still picture |
| `Formats` | What the camera offers |

Some decisions behind it:

- **A crash here ends the cameras of all programs on the PC.** Nothing from the pipe is used before it is checked, and no call from Windows ever waits for the app.
- **Low delay is worth more than an even pace.** A new picture goes out at once, up to 30 % of an interval early. Without a new one, the last one goes out again after 100 ms.
- **No graphics card is needed.** Browsers and most other programs ask for pictures in normal memory, so the way through the graphics card would only add delay.

## When something goes wrong

- **The camera shows the still picture:** the app is not running or gets no pictures from the phone. `trace.ps1` tells which.
- **A second program gets no picture:** Windows gives a camera to one program at a time. Since version 24H2 this can be changed in Settings > Bluetooth & devices > Cameras > OpenSource Phone Webcam > Advanced > Allow multiple apps to use the camera at the same time.
- **Nothing helps:** as administrator, `trace.ps1 start`, use the camera, `trace.ps1 stop`. This prints what the DLL did: formats, connections to the app with the reason for each end, number of new and repeated pictures and their delay. The camera service itself writes into the Event Viewer under Applications and Services Logs > Microsoft > Windows > MF-FrameServer.

See [NOTICE.md](NOTICE.md) for the origin of the code.
