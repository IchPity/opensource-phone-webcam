# Implementation Plan

## Milestones

| # | Goal | Done when | Status |
|---|---|---|---|
| 1 | Virtual camera (C++) | Windows programs show the picture it gets, or a placeholder | In progress |
| 2 | Desktop program feeds the virtual camera | A picture sent by a normal program appears in the camera | In progress |
| 3 | Android app streams over USB (through adb) | The phone picture runs in the preview on the PC and latency is measured | In progress |
| 4 | Connect all parts | The phone picture appears in a video call (first usable version) | Open |
| 5 | Wi-Fi | QR code pairing, encryption and discovery work | In progress |
| 6 | Controls | Camera switching, resolution, frame rate, phone position and reconnecting work | In progress |
| 7 | Microphone | The voice arrives in a video call, in time with the picture | Open |
| 8 | Release | Installer and APK are tested with several programs and phones | Open |

## Contracts

The parts are built at the same time against fixed interfaces:

- [Phone protocol](../protocol/PROTOCOL.md) between the Android app and the Windows app
- [Frame pipe](../protocol/FRAME-PIPE.md) between the Windows app and the virtual camera
- [Test vectors](../protocol/test-vectors) that every implementation is checked against

## Decisions

| Topic | Decision | Reason |
|---|---|---|
| USB | Through the adb server first | Quick to build; needs USB debugging. Android Open Accessory may follow |
| Protocol | Length-prefixed packets over TCP | One protocol for both transports. RTP over UDP only if measurements show TCP is not enough |
| Encryption | TLS with pinned certificates, over USB as well | One code path, and other programs on the PC or phone cannot listen in |
| Pairing | Compare a code, or scan a QR code | Works without a server and without accounts |
| Video | H.264, 720p at 30 fps by default, up to 1080p at 60 fps | Hardware encoders everywhere |
| Sound | Uncompressed, over the same connection as the video | No codec delay, and small next to the video |
| Microphone in Windows | The driver VB-CABLE, which the user installs from inside the app | Unlike a camera, a microphone needs a kernel driver signed by Microsoft. To get one of our own signed takes a registered business and a yearly certificate. The open source driver we found is not signed by Microsoft, and its microphone does not pass on any sound |
| Phone position | The phone turns, levels and crops the picture before encoding | Best quality, and the PC always gets a finished 16:9 picture |
| Android camera | Camera2 with an OpenGL stage | Free rotation needs its own rendering anyway, and Camera2 gives control over frame rate and lens |
| Desktop app | C# with WPF | |
| Virtual camera | C++ with `MFCreateVirtualCamera` | Based on an existing sample, see [NOTICE](../windows/virtual-camera/NOTICE.md) |
| Frames to the camera | Named pipe instead of shared memory | Works from a normal user account into the camera service, see [Frame pipe](../protocol/FRAME-PIPE.md) |
| Bluetooth | Dropped | Not enough bandwidth for video |

## Main Risk

The virtual camera media source is loaded by a Windows service, not by the desktop app. It has to be registered with administrator rights and is harder to debug. It is therefore also tested in a normal process, without registration.

## Working Method

Small steps, each with a result that can be checked. One commit per step, pushed directly to `main`.
