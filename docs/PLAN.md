# Implementation Plan

The riskiest part is the Windows virtual camera, so it is built first.

## Milestones

| # | Goal | Done when | Status |
|---|---|---|---|
| 1 | Virtual camera showing a test pattern (C++) | The Windows Camera app and a video call or streaming program show the pattern | Next |
| 2 | Desktop program feeds the virtual camera | A picture sent by a normal program appears in the camera | Open |
| 3 | Android app streams over USB (`adb forward`) | The phone picture runs in a preview window on the PC and latency is measured | Open |
| 4 | Connect all parts | The phone picture appears in a video call (first usable version) | Open |
| 5 | Wi-Fi | QR code pairing, encryption and discovery work | Open |
| 6 | Controls | Camera switching, resolution, frame rate and reconnecting work | Open |
| 7 | Release | Installer and APK are tested with several programs and phones | Open |

## Decisions

| Topic | Decision | Reason |
|---|---|---|
| USB | ADB port forwarding first | Quick to build; needs USB debugging. Android Open Accessory may follow |
| Protocol | Length-prefixed packets over TCP, with TLS on Wi-Fi | One protocol for both transports. RTP over UDP only if measurements show TCP is not enough |
| Video | H.264, 720p at 30 fps first, then 1080p | Start small |
| Desktop app | C# with WPF | |
| Virtual camera | C++ with `MFCreateVirtualCamera` | Based on an existing sample, after checking its license |
| Bluetooth | Dropped | Not enough bandwidth for video |

## Main Risk

The virtual camera media source is loaded by a Windows service, not by the desktop app. It has to be registered with administrator rights, is harder to debug, and sharing frames with the app needs suitable access rights.

## Working Method

Small steps, each with a result that can be checked. One commit per step, pushed directly to `main`.
