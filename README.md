<div align="center">

<img src="assets/logo.svg" width="96" alt="">

# OpenSource Phone Webcam

**Your Android phone as the webcam and microphone of your Windows 11 PC.**

[![Windows](https://github.com/IchPity/opensource-phone-webcam/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/IchPity/opensource-phone-webcam/actions/workflows/windows.yml)
[![Android](https://github.com/IchPity/opensource-phone-webcam/actions/workflows/android.yml/badge.svg?branch=main)](https://github.com/IchPity/opensource-phone-webcam/actions/workflows/android.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

<img src="assets/positions.svg" width="800" alt="A phone that stands upright, lies on its side, leans at an angle or stands upside down. The picture on the PC is upright every time.">

</div>

> [!IMPORTANT]
> **There is no download yet.** The first version is being finished. Until then you can [build it yourself](docs/building.md). What works and what has not been tried yet is under [Status](#status).

- **A normal webcam for your programs:** Teams, Zoom, OBS, browsers and everything else that has a camera setting.
- **Place the phone any way you like.** The picture turns with it and even stays level when the phone leans at an angle.
- **By cable or over Wi-Fi.** Set up once, and from then on it connects by itself.
- **Better than most webcams:** all cameras of the phone, zoom, light, focus and up to 1080p with 60 pictures per second, if the phone can do it.
- **Private.** No account, no cloud, no ads, no watermark. Everything stays between your phone and your PC, encrypted.

## Get started

You need a PC with **Windows 11** and an Intel or AMD processor, and a phone with **Android 8 or newer**.

1. Download the `.msi` file from the [latest release](https://github.com/IchPity/opensource-phone-webcam/releases/latest) and install it on the PC.
2. Start **OpenSource Phone Webcam**. It shows you how to get the app on the phone and connects the two.
3. In your video program, choose the camera **OpenSource Phone Webcam**.

The [user guide](docs/user-guide.md) ([auf Deutsch](docs/user-guide.de.md)) explains every step and helps if something does not work.

## Good to know

- **Windows warns before the installation**, because the installer has no paid certificate. The [guide](docs/user-guide.md#1-install-the-program-on-the-pc) shows how to continue.
- **Windows 10 is not supported.** It has no way to add a camera without a driver of its own. PCs with an ARM processor, for example Snapdragon, do not work yet.
- **The cable needs a setting on the phone** called USB debugging. The app shows where it is. Wi-Fi works without it.
- **The microphone needs a driver from another maker**, because Windows accepts microphones only from signed drivers. It is called [VB-CABLE](https://www.vb-cable.com), comes from VB-Audio, and is donationware: free at home, a license is due at work. It is not part of this project. The app helps you to set it up, and without it only the picture works.
- **Your phone may be able to do this by itself.** Some phones with Android 14 or newer have *Webcam* among their USB settings. That is simpler, but only works by cable.

## Status

Every change is tested automatically: the camera in the real camera service of Windows, the installer including updates and removal, and the phone app in emulators with Android 8 and 17.

Not tried yet: real phones, and the camera in Teams and Zoom. If you try it, [tell us how it went](https://github.com/IchPity/opensource-phone-webcam/issues).

## More

| | |
|---|---|
| [User guide](docs/user-guide.md) · [Anleitung](docs/user-guide.de.md) | Setting up, placing the phone, help |
| [Privacy and security](docs/privacy.md) | What is stored, what is sent, and how the connection is protected |
| [Building from source](docs/building.md) | All parts, step by step |
| [Architecture](docs/architecture.md) | How it works and why it is built this way |
| [Contributing](CONTRIBUTING.md) | Reporting problems and changing the code |

## License

[MIT](LICENSE). The licenses of the libraries that are included are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
