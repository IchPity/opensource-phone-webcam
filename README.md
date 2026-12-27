<div align="center">

```text
+----------------------------+
|      LOGO PLACEHOLDER      |
+----------------------------+
```

# OpenSource Phone Webcam

**Use your Android phone as a webcam for your Windows PC.**

![Status](https://img.shields.io/badge/status-planning%20%2F%20pre--development-orange)
![Android](https://img.shields.io/badge/Android-app-3DDC84?logo=android&logoColor=white)
![Windows](https://img.shields.io/badge/Windows%2011-app-0078D4)
![License](https://img.shields.io/badge/license-MIT-blue)

</div>

> [!IMPORTANT]
> **This project is in the planning phase.** There is no application code, no driver, no build and no download yet. Every feature described below is **planned**, not implemented.

---

## Table of Contents

- [About](#about)
- [Goals and Motivation](#goals-and-motivation)
- [Planned Features](#planned-features)
- [Connection Modes](#connection-modes)
- [Technology Stack](#technology-stack)
- [Planned Architecture](#planned-architecture)
- [Requirements](#requirements)
- [Planned Installation](#planned-installation)
- [Project Structure](#project-structure)
- [Privacy and Security](#privacy-and-security)
- [Known Technical Limitations](#known-technical-limitations)
- [Roadmap](#roadmap)
- [Contributing](#contributing)
- [License](#license)
- [Project Status](#project-status)

## About

OpenSource Phone Webcam is a planned pair of applications: an **Android app** that captures video and a **Windows application** that receives it and offers it to other programs as a normal webcam, for video calls, streaming and recording.

## Goals and Motivation

- Reuse the good camera you already own.
- Offer an open, inspectable alternative with no watermarks or accounts.
- Keep video on your own cable or local network, with no cloud relay.
- Build a modular design that can grow to new transports and codecs.

> [!TIP]
> Some phones running Android 14 QPR1 or newer offer a **built-in USB webcam mode** (under the USB settings), if the manufacturer enabled it. If yours does, you may not need extra software. This project aims to cover phones without it, add Wi-Fi, and provide more control.

## Planned Features

| Area | Feature | Status |
|---|---|---|
| Connection | USB-C cable | 📋 Planned |
| Connection | Wi-Fi (local network) | 📋 Planned |
| Connection | Bluetooth | 🔬 Under evaluation |
| Camera | Front and rear camera, switching between lenses | 📋 Planned |
| Video | Selectable resolution and frame rate | 📋 Planned |
| Video | Low latency and stable transmission | 🎯 Design goal |
| Windows | Appears as a standard webcam (virtual camera) | 📋 Planned |
| Android app | Connect, choose camera, start/stop, show connection and quality | 📋 Planned |
| Windows app | Discover phone, connect, receive video, camera settings, manage connections | 📋 Planned |
| Audio | Phone as microphone | 💤 Not in the initial scope |

## Connection Modes

| Mode | Expected latency | Expected stability | Planned role |
|---|---|---|---|
| **USB-C** | Lowest | Highest | Primary mode, built first |
| **Wi-Fi** | Low, network dependent | Depends on router and interference | Second mode |
| **Bluetooth** | High | Limited bandwidth | Not recommended for video |

These are expectations to be measured, not test results.

**USB options to evaluate:**

| Option | Advantage | Drawback |
|---|---|---|
| ADB port forwarding | Simple and reliable for a prototype | Requires USB debugging, unsuitable for most users |
| USB tethering | Reuses the network transport | Manual setup; may change the PC's internet route |
| Android Open Accessory | No debugging mode needed | More complex; needs USB handling on Windows |

**Bluetooth** does not provide enough practical bandwidth for good video. It is at most a candidate for pairing or remote control.

## Technology Stack

These are **proposed** choices to be confirmed by prototypes in the research phase.

| Component | Proposal | Reason |
|---|---|---|
| Android language | Kotlin | Recommended for current Android APIs and asynchronous streaming code |
| Camera | CameraX, with Camera2 where needed | Broad device support with access to advanced controls |
| Encoding | `MediaCodec` (H.264) | Hardware encoding and wide compatibility |
| Android build | Android Studio, Gradle | |
| Windows UI | C# (.NET) | Fast UI development |
| Virtual camera | C++ with Media Foundation (`MFCreateVirtualCamera`) | Runs in user mode, no kernel driver |
| Decoding | Media Foundation | Built into Windows, hardware accelerated |
| Transport | RTP-style over UDP (Wi-Fi), framed stream over TCP (USB) | WebRTC is the alternative to compare |
| Discovery | mDNS / DNS-SD | Finds the PC or phone on the local network |

## Planned Architecture

```mermaid
flowchart LR
    subgraph Phone["Android app"]
        CAM[Camera] --> ENC[H.264 encoder] --> TX[Transport]
    end
    subgraph PC["Windows"]
        RX[Transport] --> DEC[Decoder] --> SHM[Frame buffer<br/>shared memory]
        SHM --> VCAM[Virtual camera<br/>media source]
        UI[Desktop app] --- RX
    end
    TX -- "USB or Wi-Fi" --> RX
    UI -. "control messages" .-> TX
    VCAM --> APPS[Video call and streaming apps]
```

Design principles:

- **Separate media and control channels.**
- **Transport behind an interface**, so USB and Wi-Fi share the same pipeline.
- **Versioned protocol**, so app and desktop versions can detect incompatibility.
- **Prefer fresh frames:** drop late frames instead of building up delay.

## Requirements

Planned, subject to change:

| Component | Requirement |
|---|---|
| Phone | Android 8.0 (API 26) or newer with hardware H.264 encoding |
| PC | Windows 11 (build 22000 or newer) |
| Connection | USB data cable, or phone and PC on the same local network |
| Android development | Current stable Android Studio and Android SDK |
| Windows development | Visual Studio with .NET and C++ desktop workloads, Windows 11 SDK |

**Windows 10** does not provide the planned virtual camera API. Supporting it would require a separate DirectShow or driver-based solution and is out of the initial scope.

## Planned Installation

> [!NOTE]
> These steps **do not work yet**. There is nothing to build yet. File names and solution names are placeholders.

```bash
git clone https://github.com/IchPity/opensource-phone-webcam.git
cd opensource-phone-webcam

# Android app
cd android
./gradlew installDebug

# Windows app (from a Developer PowerShell)
cd ../windows
msbuild PhoneWebcam.sln /restore /p:Configuration=Release /p:Platform=x64
```

For end users, a signed Windows installer and an Android release package are planned.

## Project Structure

Current:

```text
opensource-phone-webcam/
├── .gitignore
├── CONTRIBUTING.md
├── LICENSE
├── README.md
├── SECURITY.md
└── docs/
    └── PLAN.md
```

Planned:

```text
opensource-phone-webcam/
├── android/            # Android app
├── windows/
│   ├── app/            # C# desktop application
│   └── virtual-camera/ # C++ media source
├── protocol/           # Protocol specification shared by both sides
└── docs/               # Design notes and measurements
```

## Privacy and Security

A webcam stream is highly sensitive. Planned commitments:

- No cloud servers, accounts or telemetry.
- Explicit pairing (QR code or PIN) before a PC can receive video.
- Encrypted transmission over Wi-Fi.
- A visible indicator and notification while the camera is active.
- The camera never starts remotely without prior consent on the phone.
- No open network service when the app is not in use.

See [SECURITY.md](SECURITY.md) for reporting vulnerabilities.

## Known Technical Limitations

These are expected challenges, not solved problems.

| Challenge | Why it matters |
|---|---|
| Virtual camera | The C++ media source is loaded by a Windows service, which complicates permissions, debugging and data exchange with the app |
| App compatibility | Some programs may not list or correctly use a virtual camera; each needs testing |
| Latency | Capture, encoding, transport, decoding and display all add delay |
| Wi-Fi quality | Congestion, guest networks and client isolation can block or degrade the stream |
| Heat and battery | Continuous capture and encoding can cause throttling |
| Android fragmentation | Available lenses, resolutions and frame rates differ per device; not all lenses are exposed to apps |
| Background limits | Android restricts camera use when the app is not visible; a foreground service is required |
| Code signing | An unsigned installer triggers Windows SmartScreen warnings |

## Roadmap

The working order and technical decisions are in [docs/PLAN.md](docs/PLAN.md). It builds the virtual camera first and replaces the order and the Bluetooth and RTP proposals in this README where they differ.

- [ ] **Phase 0: Preparation** (current): documentation and project layout
- [ ] **Phase 1: Research:** virtual camera sample, USB options, latency measurements
- [ ] **Phase 2: USB prototype:** capture, encode, transfer and preview on the PC
- [ ] **Phase 3: Virtual camera:** make the stream available to Windows applications
- [ ] **Phase 4: Wi-Fi:** discovery, pairing and encryption
- [ ] **Phase 5: Controls and UI:** camera selection, resolution, frame rate, quality display
- [ ] **Phase 6: Release:** installer, signing, compatibility testing

## Contributing

Experience with Android camera APIs, Media Foundation or low-latency video is especially welcome. Please read [CONTRIBUTING.md](CONTRIBUTING.md).

## License

Released under the [MIT License](LICENSE). Third-party components will keep their own licenses. Video codec patents (for example for H.264) are separate from source code licensing.

## Project Status

**Planning / Pre-Development.** No functional software exists yet.
