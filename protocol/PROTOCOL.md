# Phone Protocol

Version 1. This document is the contract between the Android app ("phone") and the Windows app ("PC"). Change it first, then the code on both sides, and keep the [test vectors](test-vectors) in step.

## Overview

- The phone listens, the PC connects. This is the direction in which adb can reach a phone on a cable, and the PC needs no inbound firewall rule.
- One TCP connection carries everything, always inside TLS, over USB as well as Wi-Fi.
- One PC at a time.
- The phone is the source of truth for all settings. The PC asks for changes, the phone answers with what is in effect.
- The phone turns the picture upright and brings it to the output size before encoding. The PC never has to rotate anything.
- Sound is optional. The microphone stays off until the user switches it on, and only the phone can do that.

## Transport

| | USB | Wi-Fi |
|---|---|---|
| Address | The phone port, through a tunnel of the adb server | Address and port from DNS-SD, or typed in by the user |
| Phone listens on | loopback | all interfaces, only if the user allowed Wi-Fi |

The phone uses TCP port **47653**. If it is taken, the phone tries 47654 to 47657, and the PC tries the same range over USB.

Over USB the PC asks the adb server on `127.0.0.1:5037` for a tunnel: `host:transport:<serial number>`, then `tcp:<phone port>` on the same connection, each with its length in front as four hexadecimal digits. After the second `OKAY` the connection leads to the phone. `FAIL` means that nothing listens at this port. If that is so for the whole range, the app is not switched on, which is not an error. Nothing has to be set up or removed on the PC for this.

To see which phone is on the cable and whether its app is switched on, the PC connects from time to time, finishes the TLS handshake, and leaves without sending `hello`. The phone ignores such visits: it shows nothing and keeps nothing about them.

For tests by hand, `adb forward tcp:47653 tcp:47653` makes the phone reachable at `127.0.0.1:47653`. adb accepts connections there even when nothing listens on the phone, and closes them again before the TLS handshake finishes.

Both sides set `TCP_NODELAY`. The phone limits its send buffer to 256 KiB, so that a slow link becomes visible as a growing queue instead of hidden delay.

### Discovery over Wi-Fi

While Wi-Fi is allowed and the app is switched on, the phone announces `_phonewebcam._tcp` with its display name as the instance name.

| TXT key | Value |
|---|---|
| `v` | `1` |
| `id` | First 16 hex digits (lowercase) of the phone fingerprint |
| `pt` | Only while a scanned QR code waits for its PC: the pairing tag, see [QR code](#qr-code) |

### TLS

TLS 1.3, or 1.2 as the minimum. Both sides present a self-signed certificate with an EC P-256 key that is created once and kept. There is no certificate authority and no host name check. Instead, the identity of a device is its **fingerprint**: the SHA-256 of the DER-encoded certificate (32 bytes), `F_pc` and `F_ph` below.

## Framing

Every message has an 8-byte header, followed by the payload. All numbers are big-endian.

| Offset | Type | Field |
|---|---|---|
| 0 | u8 | Type: `1` control, `2` video, `3` audio |
| 1 | u8 | Flags, depends on the type. Unknown bits are ignored |
| 2 | u16 | Reserved, `0`. Ignored by the receiver |
| 4 | u32 | Payload length in bytes |

- A control payload has at most 65,536 bytes, an audio payload at most 9,616 bytes, any other payload at most 4,194,304 bytes. The receiver closes the connection on a larger length without reading the payload.
- Messages of an unknown type are skipped, but only in a session. Before that they close the connection.

### Control messages

A control payload is one JSON object in UTF-8 with a string field `type`. Unknown types and unknown fields are ignored. A message with a missing or malformed required field is answered with the error `bad_message`. In a session this is not fatal, before it the connection ends.

Binary values are base64url without padding. Times are integers in microseconds of the sender's monotonic clock.

### Video messages

Flag bit 0 (`0x01`) marks a key frame.

| Offset | Type | Field |
|---|---|---|
| 0 | u32 | Sequence number, starts at 0 with every stream start and increases by one per picture. There is no gap, because the phone leaves pictures out **before** it encodes them |
| 4 | u64 | Capture time in microseconds, same clock as in `ping` and `pong` |
| 12 | u16 | Picture width |
| 14 | u16 | Picture height |
| 16 | | One H.264 access unit in Annex B format |

- H.264, 8 bit, 4:2:0, progressive, no B-frames, colors in BT.709 limited range.
- A key frame contains SPS, PPS and an IDR picture. The first frame of a stream is a key frame. After that, they only come when the size changes or the PC asks for one.
- The size may change in the middle of a stream, but only at a key frame.

### Audio messages

| Offset | Type | Field |
|---|---|---|
| 0 | u64 | Position of the first sample, counted from `0` every time the microphone starts. A gap means the phone dropped sound |
| 8 | u64 | Capture time of the first sample in microseconds, same clock as in `ping` and `pong` |
| 16 | | 1 to 4,800 samples: 48,000 per second, mono, signed 16 bit, **little-endian** |

- A message normally carries 20 ms (960 samples).
- The sound is not compressed. Its 768 kbit/s hardly matter next to the video, and it saves the delay of a codec.
- Sound goes first: it never waits behind more than one video message. On a slow link the phone drops pictures, and sound only when more than 500 ms of it are waiting.
- The PC uses the capture times to keep sound and picture together. On a link with at least 10 Mbit/s, the sound is at most 45 ms ahead of the picture and at most 125 ms behind it. The PC delays the sound for that if necessary, but never the picture.

## Session

```text
PC                                    Phone
|--- TCP connect, TLS handshake ------->|
|--- hello ---------------------------->|
|<-------------------------- hello -----|
|        (pairing, if necessary)        |
|<--- capabilities, settings, status ---|   the session starts here
|--- start, start_audio --------------->|
|<----- status, then video and audio ---|
|--- set, keyframe, ping, stop, ... --->|
|<-- settings, status, pong, video, ... |
|--- bye ------------------------------>|
```

Limits:

- TLS handshake and `hello`: 10 seconds. Pairing: 90 seconds.
- In a session the PC sends `ping` every second, and the phone sends `status` at least every two seconds. Six seconds without any message from the other side means that the connection is lost.
- The phone handles at most four connections that are not yet in a session. USB and Wi-Fi count separately, so nobody in the network can block the cable.
- If the PC that is already in a session connects again, the new connection replaces the old one. Any other PC gets the error `busy`.

### hello

```json
{"type":"hello","protocol":{"min":1,"max":1},"name":"OFFICE-PC","app":"1.0.0"}
{"type":"hello","protocol":{"min":1,"max":1},"name":"Pixel 8","app":"1.0.0","model":"Google Pixel 8","os":"Android 16","paired":true}
```

The PC speaks first. The phone always answers with its own `hello`, even if the versions do not match. Both sides use the highest version that both support. Without a common version, the phone sends the error `incompatible_version` right after its `hello`, and the PC compares the two ranges to tell its user which app has to be updated. `paired` tells whether the phone already trusts this PC.

Names come from the other side: show them as plain text, without control characters, and shortened to 64 characters.

### capabilities

```json
{"type":"capabilities","orientationSensor":true,"cameras":[
  {"id":"0","facing":"back","kind":"main","focalLength":26,
   "zoom":{"min":0.6,"max":8.0},
   "exposure":{"min":-2.0,"max":2.0,"step":0.1667},
   "torch":true,
   "modes":[{"width":1280,"height":720,"fps":[24,30,60]},{"width":1920,"height":1080,"fps":[24,30]}]}]}
```

| Field | Values |
|---|---|
| `facing` | `back`, `front`, `external` |
| `kind` | `main`, `ultrawide`, `tele`, `front`, `other` |
| `focalLength` | 35 mm equivalent in millimeters, `0` if unknown |
| `exposure` | Compensation in EV. `min` = `max` = `0` if not supported |
| `modes` | Output sizes and frame rates, whatever the position of the phone. Always 16:9 landscape |

### settings and set

The phone sends the complete settings after every change, no matter who caused it:

```json
{"type":"settings","settings":{
  "camera":"0","width":1280,"height":720,"fps":30,"bitrate":0,
  "zoom":1.0,"exposure":0.0,"torch":false,"focus":"auto",
  "mirror":false,"framing":"fill","orientation":"auto","tilt":0.0}}
```

The PC sends only what it wants to change:

```json
{"type":"set","settings":{"orientation":"left","framing":"blur"}}
```

| Setting | Values |
|---|---|
| `camera` | An `id` from `capabilities`. A new camera starts with zoom 1 and exposure 0 |
| `width`, `height`, `fps` | A mode of that camera. When the camera changes and the mode is not available, the phone picks the closest one |
| `bitrate` | kbit/s, `0` = automatic |
| `zoom` | Within the range of the camera |
| `exposure` | EV, within the range of the camera |
| `focus` | `auto`, or `locked` to keep the current distance |
| `mirror` | Flips the finished picture horizontally |
| `framing` | See [Framing the picture](#framing-the-picture) |
| `orientation`, `tilt` | See [Position of the phone](#position-of-the-phone) |

Numbers out of range are moved to the nearest allowed value. An unknown camera, mode or word is not applied and answered with the error `unsupported_setting`; the other settings in the same message still apply. The phone remembers its settings.

### start, stop, keyframe

```json
{"type":"start"}
{"type":"stop"}
{"type":"keyframe"}
```

`start` opens the camera, `stop` closes it. The phone answers both with `status`. `keyframe` asks for a key frame as soon as possible, for example after a decoder error.

For a PC, the camera only opens when the user has switched the app on, the PC is paired, and the PC has sent `start`. While the camera is open, the phone shows a notification.

### start_audio, stop_audio

```json
{"type":"start_audio"}
{"type":"stop_audio"}
```

The PC sends `start_audio` when a program listens, and `stop_audio` when none does any more. Both are independent of `start` and `stop`, and the phone answers them with `status`.

The microphone only runs when the user has switched on the app **and** the microphone, the PC is paired, and the PC has sent `start_audio`. The PC cannot switch the microphone on, but its request stays in effect until `stop_audio` or the end of the session. So the sound starts as soon as the user switches the microphone on. While it runs, the notification says so.

### status

```json
{"type":"status","streaming":true,"width":1280,"height":720,"fps":30,"bitrate":6000,
 "measuredFps":29.9,"dropped":0,
 "position":"right","angle":88.4,"rotation":180.0,
 "battery":81,"charging":true,"thermal":"normal","problem":null,"microphone":"ready"}
```

| Field | Meaning |
|---|---|
| `width`, `height`, `fps`, `bitrate` | What the encoder is working with now |
| `measuredFps`, `dropped` | Frames per second leaving the encoder; pictures left out since `start` because link or encoder were behind |
| `position` | How the phone is held: `up`, `right`, `down`, `left`, `flat`, or `unknown` without a sensor |
| `angle` | Measured rotation in degrees, `null` when `flat` or `unknown` |
| `rotation` | Clockwise rotation currently applied to the raw camera picture, in degrees |
| `thermal` | `normal`, `warm`, `hot` |
| `problem` | `null`, or why there is no picture: `camera_in_use`, `camera_disabled`, `camera_permission`, `camera_failed`, `encoder_failed`, `too_hot` |
| `microphone` | `off`: the user has not switched it on. `ready`: switched on, but the PC has not asked for sound. `on`: the sound is being sent. `silenced`: Android only delivers silence, for example during a phone call. `failed`: it cannot be opened |

### ping and pong

```json
{"type":"ping","id":7,"time":81234567}
{"type":"pong","id":7,"time":81234567,"received":99887766}
```

Either side may send `ping`; the other side answers at once. `received` is the clock of the answering side. With the round trip `rtt`, the PC estimates the clock offset as `received + rtt / 2 - now`, prefers samples with a small `rtt`, and uses it to turn capture times into latency. While it sends video or sound, the phone sends about 15 per second. It takes a late answer for a slow link and lowers the bit rate, so the PC must not let them wait behind other work.

### error and bye

```json
{"type":"error","code":"busy","message":"Connected to OFFICE-PC","fatal":true}
{"type":"bye","reason":"user"}
```

After a fatal error or `bye`, the sender closes the connection. `message` is English text for logs; the user interface translates `code`:

`incompatible_version`, `bad_message`, `not_paired`, `pairing_rejected`, `pairing_failed`, `busy`, `unsupported_setting`, `internal`.

| `reason` | Meaning |
|---|---|
| `user` | Disconnected on purpose. Do not reconnect by yourself |
| `off` | App switched off |
| `replaced` | A new connection of the same PC took over |
| `unpaired` | The sender has removed the pairing. The receiver removes it as well |

## Pairing

A PC that is not paired can do nothing but pair. Both sides store the fingerprint of the other side once pairing succeeds. The PC only accepts video from a phone it has paired with, so it also starts pairing when the phone reports `paired: true` but the PC does not know the phone.

The phone only accepts pairing requests while its app is on the screen, one at a time. Otherwise it answers `not_paired`.

In the formulas, `|` joins bytes, quoted labels are ASCII, and nonces and secrets are 32 random bytes.

### Compare a code

For USB, and for Wi-Fi without a QR code. The commitment makes sure that nobody in the middle can search for a matching code.

```json
{"type":"pair_request","method":"code","commitment":"<SHA-256('pw1 commit' | F_pc | F_ph | N_pc)>"}
{"type":"pair_challenge","nonce":"<N_ph>"}
{"type":"pair_reveal","nonce":"<N_pc>"}
{"type":"pair_result","ok":true}
```

1. The PC sends the commitment, the phone answers with its nonce, the PC reveals its own.
2. The phone checks the commitment. If it is wrong, it sends the fatal error `pairing_failed`.
3. Both show the code: the first four bytes of `SHA-256('pw1 code' | F_pc | F_ph | N_pc | N_ph)` as a big-endian number modulo 1,000,000, always six digits, for example `048 213`.
4. The user compares the codes and allows or denies the PC on the phone.
5. Over Wi-Fi the PC stores the phone only after the user has confirmed the code on the PC as well. For the phone the session starts with `pair_result`, so the PC already sends `ping` while it waits for its user, but no `start`. If the user says that the codes differ, or does not answer within 90 seconds, the PC sends `bye` with the reason `unpaired`.

If the user denies or does not answer, `pair_result` has `"ok":false` and a `reason`: `rejected`, `timeout`.

### QR code

The PC shows a QR code with a new secret `S`. It is valid for five minutes and for one phone:

```text
phonewebcam://pair?v=1&n=<PC name, percent-encoded>&f=<F_pc>&s=<S>
```

1. The phone scans the code inside the app, keeps it for five minutes, and announces the pairing tag `pt`: the first 16 hex digits (lowercase) of `SHA-256('pw1 tag' | S)`.
2. The PC finds the phone by this tag, or by an address the user types in, and connects.
3. The PC sends its proof, the phone answers with its own:

```json
{"type":"pair_request","method":"qr","proof":"<HMAC-SHA256(S, 'pw1 pc' | F_pc | F_ph)>"}
{"type":"pair_result","ok":true,"proof":"<HMAC-SHA256(S, 'pw1 phone' | F_ph | F_pc)>"}
```

The phone accepts if `F_pc` matches the scanned one and the proof is right. The PC stores the phone if the phone's proof is right. Both compare in constant time and then forget `S`. If the phone has no matching code, `pair_result` has `"ok":false` and the reason `expired` or `mismatch`.

## Position of the phone

The user can put the phone down any way they like. The picture is always upright and always fills a 16:9 frame.

A position is named after the direction in which the **top edge** of the phone points when you look at its screen. The angle `D` is the clockwise rotation of the phone, starting at the normal upright position.

| Position | Angle `D` | Charging port (usually) points |
|---|---|---|
| `up` | 0° | down |
| `right` | 90° | left |
| `down` | 180° | up |
| `left` | 270° | right |

The setting `orientation` decides where `D` comes from:

| Value | Behavior |
|---|---|
| `auto` | Follows gravity in steps of 90° |
| `level` | Follows gravity continuously, so the horizon stays level even if the phone leans at an angle |
| `up`, `right`, `down`, `left` | Fixed, for example when the phone lies flat and gravity says nothing |

With the accelerometer values `x`, `y`, `z`, the measured angle is `atan2(-x, y)` in the range 0° to 360°.

- **Flat:** the phone counts as flat when `sqrt(x² + y²)` is below 0.34 of the total, and as no longer flat above 0.42. While it is flat, the last angle stays in effect.
- **`auto`** changes the position when the measured angle is more than 55° away from the current position for 300 ms, so it does not flicker around the diagonals.
- **`level`** smooths the angle without a visible delay, and takes the short way across 0°.

`tilt` is an additional clockwise rotation from -45° to 45° on top of any of these.

The clockwise rotation of the raw camera picture, with the sensor orientation `S` reported by Android, is

```text
back camera:   R = S + D + tilt   (mod 360)
front camera:  R = S - D + tilt   (mod 360)
```

Front camera pictures are not mirrored: everyone sees them as if they were standing in front of the camera. `mirror` is applied last.

### Framing the picture

The rotated picture rarely matches the output exactly. For a camera picture of `w` × `h`, an output of `W` × `H`, and `c = |cos R|`, `s = |sin R|`, the scale `k` is:

| `framing` | Result | Scale |
|---|---|---|
| `fill` | No borders, the edges are cut off | `max((W·c + H·s) / w, (W·s + H·c) / h)` |
| `fit` | The whole picture with black borders | `min(W / (w·c + h·s), H / (w·s + h·c))` |
| `blur` | Like `fit`, on top of a blurred and darkened `fill` | both |

The picture stays centered. The phone chooses a camera size that needs no enlargement (`k` ≤ 1) if the camera offers one at the wanted frame rate. Held upright, this usually means a larger size than the output.
