# Architecture

```mermaid
flowchart LR
    subgraph phone["Phone app (Kotlin)"]
        camera[Camera] --> stage["Picture stage<br/>turns, levels, crops"] --> encoder[H.264 encoder] --> server[Server]
        mic[Microphone] -.-> server
    end
    subgraph pc["Windows app (C#)"]
        client[Client] --> decoder[Decoder] --> pipe[Frame pipe]
        decoder --> preview[Preview]
        client -.-> sound[Sound output]
    end
    subgraph windows["Windows"]
        dll["Virtual camera (C++)<br/>in the camera service"]
        cable["VB-CABLE<br/>(optional driver)"]
    end
    server == "one TLS connection,<br/>USB or Wi-Fi" ==> client
    pipe == "named pipe" ==> dll
    sound -.-> cable
    dll --> programs["Teams, Zoom, OBS,<br/>browser"]
    cable -.-> programs
```

## The parts

| Folder | Task |
|---|---|
| [`android/protocol`](../android/protocol) | Messages, pairing and the geometry of the picture. Plain Kotlin, tested without a phone |
| [`android/engine`](../android/engine) | Camera, picture stage, encoder, server and the service that keeps them running |
| [`android/app`](../android/app) | User interface of the phone app |
| [`windows/app/src/PhoneWebcam.Core`](../windows/app/src/PhoneWebcam.Core) | Connection, pairing, decoder and frame pipe. Knows nothing about windows and buttons |
| [`windows/app/src/PhoneWebcam.App`](../windows/app/src/PhoneWebcam.App) | User interface of the Windows app |
| [`windows/app/src/PhoneWebcam.Simulator`](../windows/app/src/PhoneWebcam.Simulator) | A simulated phone for development and tests |
| [`windows/virtual-camera`](../windows/virtual-camera) | The camera that other programs see |
| [`windows/installer`](../windows/installer) | Packs the Windows parts into one file |
| [`protocol`](../protocol) | The contracts between the parts, and test vectors that every side is checked against |

Two documents fix how the parts talk to each other. Change them first, then the code on both sides:

- [Phone protocol](../protocol/PROTOCOL.md) between phone and PC
- [Frame pipe](../protocol/FRAME-PIPE.md) between the Windows app and the virtual camera

## How a picture gets to Teams

1. A program opens the camera. The camera service of Windows loads our DLL, and the DLL asks the Windows app for pictures through the pipe.
2. The Windows app notices that somebody is watching and asks the phone to start. The phone opens its camera only now.
3. On the phone, OpenGL turns the picture upright, levels it and brings it to the chosen size. So the PC always gets a finished picture, no matter how the phone lies.
4. The encoder compresses it, and it travels through one encrypted connection.
5. The PC decompresses it and hands it to the DLL, which converts it into the format the program has asked for.

If something is too slow, old pictures are dropped. The picture may then skip, but it never lags behind more and more.

## Why it is built this way

| Decision | Reason |
|---|---|
| The phone is the server | `adb` forwards connections in this direction, and Windows needs no firewall rule |
| One TCP connection for everything, over USB as well as Wi-Fi | One code path for both. Encrypted over USB as well, so that no other program can listen in |
| Self-signed certificates, compared by their fingerprint | Works without accounts, servers and certificate authorities |
| H.264, 720p at 30 pictures per second by default | Every phone has an encoder for it, and video calls rarely show more |
| `MFCreateVirtualCamera` | Windows 11 has it built in, and it needs no driver. That is why Windows 10 is not supported |
| A named pipe instead of shared memory | Works from a normal user account into the camera service, and a crash on either side is noticed at once |
| VB-CABLE for the microphone | Windows accepts a microphone only from a kernel driver signed by Microsoft. This one is, and users install it themselves from the maker |
| No Bluetooth | Too slow for video |
