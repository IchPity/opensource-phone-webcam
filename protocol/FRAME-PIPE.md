# Frame Pipe

Version 1. This document is the contract between the Windows app and the virtual camera DLL.

## Why a pipe

Windows loads the virtual camera DLL into the camera service, which runs as `LocalService` in session 0. The app runs as a normal user in another session.

- Shared memory across sessions needs the privilege to create global objects, which a normal user does not have, and the service would have to trust memory that the user can change at any time.
- A named pipe needs no privilege, the app decides who may connect, and a crash on either side is noticed at once.
- The amount of data is no problem: 1080p at 30 fps is about 93 MB/s.

## Pipe

| | |
|---|---|
| Name | `\\.\pipe\OpenSourcePhoneWebcam.Frames.v1.<session>`, where `<session>` is the decimal Windows session ID of the app |
| Server | The app, one per session, several clients at a time |
| Client | Each active instance of the media source |
| Mode | Duplex, byte stream |

**Access:** only the user who runs the app, `LocalService` and `SYSTEM`. The two service accounts may read and write, but not create instances of the pipe: in .NET that is `PipeAccessRights.ReadWrite`, not `FullControl`. Remote clients are rejected. The app creates the first instance exclusively, so a pipe that already exists is an error.

**Client:** opens the pipe with `FILE_READ_DATA | FILE_WRITE_DATA`. Not with `GENERIC_WRITE`, because that includes the right to create instances and fails with "access denied". It adds `SECURITY_SQOS_PRESENT | SECURITY_IDENTIFICATION`, so that the server cannot act on its behalf. Any user can create a pipe with this name, so the client then asks Windows for the session of the server (`GetNamedPipeServerSessionId`) and disconnects if it is not the one in the name.

### Finding the session

The media source looks for the session of the app in this order:

1. The string attribute `{A14CFF87-8F8B-4FE2-AE90-88158D5C55F5}` on its activation object, with the full name of the pipe of a test. It has to start with `\\.\pipe\OpenSourcePhoneWebcam.Test.` and contain no further `\` or `/`. The media source ignores anything else: any user can create a camera with this attribute, and it must lead neither to a file nor to the pictures of another user.
2. The session of the process that opened the camera, from `MF_FRAMESERVER_CLIENTCONTEXT_CLIENTPID`. The camera service has no right to ask for it with `ProcessIdToSessionId`, but finds it in the list of `WTSEnumerateProcesses`. If the process is not in there, there are no pictures.
3. The active console session, but only if Windows does not name a process. Otherwise one user could get the pictures of another one who is logged in on the same PC.

## Messages

The client asks, the server answers, one question at a time. This way nothing can pile up, and the client always gets the newest frame. All numbers are little-endian, without padding.

### Request, 24 bytes

| Offset | Type | Field |
|---|---|---|
| 0 | u32 | Magic `PWFQ` (bytes `50 57 46 51`) |
| 4 | u16 | Version, `1` |
| 6 | u16 | Size of the request, `24` |
| 8 | u64 | Sequence number of the last frame the client got, `0` for none |
| 16 | u32 | Longest time to wait in milliseconds, at most `1000` |
| 20 | u32 | Flags. Bit 0: a program is using the camera right now |

### Response, 64 bytes, followed by the picture

| Offset | Type | Field |
|---|---|---|
| 0 | u32 | Magic `PWFS` (bytes `50 57 46 53`) |
| 4 | u16 | Version, `1` |
| 6 | u16 | Size of this header, `64` |
| 8 | u32 | Status, see below |
| 12 | u32 | Picture size in bytes, `0` unless the status is `0` |
| 16 | u64 | Sequence number, starts at `1` and increases with every frame |
| 24 | i64 | Capture time on the phone, converted to `QueryPerformanceCounter` ticks of the PC. `0` if unknown |
| 32 | u32 | Format, `1` = NV12 |
| 36 | u32 | Width, even, 16 to 3840 |
| 40 | u32 | Height, even, 16 to 2160 |
| 44 | u32 | Stride, bytes per row of both planes, at least the width, at most 8192 |
| 48 | u32 | Color matrix, `1` = BT.601, `2` = BT.709 |
| 52 | u32 | Color range, `1` = limited, `2` = full |
| 56 | u64 | Reserved, `0` |

| Status | Meaning |
|---|---|
| `0` | A frame that is newer than the one the client has. The picture follows: all rows of the Y plane, then all rows of the UV plane, `stride × height × 3 / 2` bytes |
| `1` | No newer frame within the waiting time. The client repeats its last picture |
| `2` | There is no picture, for example because no phone is connected, or because its camera has only just been asked for. A picture from an earlier use is never sent. The client shows its placeholder. Sent at once when this begins, and after the waiting time while it lasts |

The server answers as soon as it has a newer frame. If several frames arrived in the meantime, it sends only the newest.

## Rules for the media source

- Everything from the pipe is untrusted input. Copy the header first, check every field against the limits above, and only then read the picture into a buffer of its own. On any violation, disconnect.
- If the pipe is missing or breaks, show the placeholder and try again every 500 ms.
- Never wait for the pipe while the camera service is calling. A worker thread does the reading.
- Deliver a new frame at once. If none arrives in time, repeat the last one, so that programs keep running. Never deliver faster than the negotiated frame rate.
- Stamp each frame with the time at which it is handed over. The capture time is only there for measuring: the virtual microphone does not know when its sound was recorded, so programs that go by time stamps would otherwise separate picture and sound by the whole latency.
- Scale and convert to whatever format the program chose. Keep the aspect ratio and fill the rest with black.

## Rules for the app

- The sequence number, the header and the picture belong together: never change a picture while it is being sent.
- A slow or stuck client must not slow down the others or the decoder.
- A client counts as a viewer while bit 0 of its last request is set and that request is less than three seconds old. The app uses this to switch the phone camera on only when a program needs it.
