# Brand

What the Android app, the Windows app and the documents have in common, so that they look and sound like one product.

## Logo

A webcam on its foot. Its eye is a phone that leans at an angle, while the lens stays level: the phone can lie in any way.

| File | Use |
|---|---|
| [`logo.svg`](logo.svg) | The source. Works on light and dark backgrounds |
| [`logo-small.svg`](logo-small.svg) | The source for 16 to 20 pixels, without the fine details |
| `windows/phone-webcam.ico` | Program, installer and start menu, 16 to 256 pixels |
| `windows/tray.ico`, `tray-live.ico`, `tray-off.ico` | Notification area: ready, camera is on, no phone |
| `windows/Logo.xaml` | The logo as a `DrawingImage` named `Logo`, sharp at any size |
| `android/res` | Launcher icon with its monochrome layer, `ic_logo`, and `ic_notification` for the status bar |

The apps refer to these files directly instead of copying them. After a change to one of the SVG files, create the others again in this folder. This needs only the .NET 10 SDK:

```powershell
dotnet run generate.cs
```

## Colors

The names follow Material 3. Every text color has a contrast of at least 4.5 : 1 on its backgrounds, `outline` at least 3 : 1.

| Name | Light | Dark | Use |
|---|---|---|---|
| `background` | `#F4F8F8` | `#0D1415` | Window, screen |
| `surface` | `#FFFFFF` | `#162022` | Cards, dialogs |
| `surfaceVariant` | `#E6EEEF` | `#223032` | Quiet areas |
| `onSurface` | `#0F1D1F` | `#E3ECED` | Text |
| `onSurfaceVariant` | `#4A5C5F` | `#A6B8BB` | Secondary text |
| `outline` | `#7A8C8F` | `#7F9296` | Borders of controls |
| `outlineVariant` | `#CBD7D9` | `#33444A` | Dividers |
| `primary`, `onPrimary` | `#0B6570`, `#FFFFFF` | `#6FD0DC`, `#00363D` | Main action, selection |
| `primaryContainer`, `onPrimaryContainer` | `#C9ECF0`, `#04343A` | `#0E4C55`, `#C9ECF0` | Selected areas |
| `live`, `onLive` | `#1A7A3A`, `#FFFFFF` | `#6BD68A`, `#00391A` | The camera is on |
| `liveContainer`, `onLiveContainer` | `#CDEFD6`, `#073D18` | `#124D26`, `#CDEFD6` | |
| `warning`, `onWarning` | `#8A5300`, `#FFFFFF` | `#F3BC62`, `#432800` | The user should do something |
| `warningContainer`, `onWarningContainer` | `#FFE7C2`, `#432800` | `#5C3A05`, `#FFE7C2` | |
| `error`, `onError` | `#B3261E`, `#FFFFFF` | `#FFB0A8`, `#5F130E` | Something does not work |
| `errorContainer`, `onErrorContainer` | `#FADAD7`, `#5A100C` | `#7A1F19`, `#FADAD7` | |

- `live` means exactly one thing: the camera is on. Nothing else is green.
- Color never stands alone. A word or an icon always says the same.
- System fonts, and light or dark as set in the system.

## Words

The full name is **OpenSource Phone Webcam**: installer, start menu, and the name of the camera in other programs. The short name is **Phone Webcam**: launcher and window title.

Texts are short and concrete. They say what happened and what to do, without technical terms. German uses "du".

| Meaning | English | German |
|---|---|---|
| The phone | phone | Handy |
| The computer | PC | PC |
| Pairing | pair | koppeln |
| `orientation` | Phone position | Lage des Handys |
| `auto` | Automatic | Automatisch |
| `level` | Always level | Immer gerade |
| `up` | Upright | Hochkant |
| `down` | Upside down | Auf dem Kopf |
| `right`, `left` | On its side, charging port on the left / right | Quer, Ladebuchse links / rechts |
| `tilt` | Straighten | Gerade ausrichten |
| `framing` | Fit the picture | Bild einpassen |
| `fill` | Fill | Ausfüllen |
| `fit` | Show everything | Alles zeigen |
| `blur` | Show everything, soft borders | Alles zeigen, weicher Rand |
| `mirror` | Mirror | Spiegeln |
| `torch` | Light | Licht |
| `exposure` | Brightness | Helligkeit |
| `focus` | Focus: Automatic, Locked | Fokus: Automatisch, Fest |
| Engine on, off | Switch on, Switch off | Einschalten, Ausschalten |
| Not connected | Not connected | Nicht verbunden |
| Connected, camera off | Ready | Bereit |
| Camera on | Live | Live |

Left and right always describe what the user sees: on the phone looking at its screen, on the PC looking into the camera that is in use. With the back camera, that is the back of the phone.
