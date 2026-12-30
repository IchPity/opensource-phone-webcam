# Building from source

Three parts: the phone app, the Windows app and the virtual camera. A fourth step packs the last two into an installer. Each part can be built on its own.

```powershell
git clone https://github.com/IchPity/opensource-phone-webcam.git
cd opensource-phone-webcam
```

GitHub builds and tests everything with every change. The [workflows](../.github/workflows) show the exact commands that are known to work.

## Phone app

You need the current [Android Studio](https://developer.android.com/studio), which brings the Android SDK and Java 25.

Open the folder `android` in Android Studio, connect a phone with USB debugging, and press **Run**. Or on the command line:

```powershell
cd android
.\gradlew installDebug
```

If Gradle does not find Java or the SDK, set `JAVA_HOME` to `C:\Program Files\Android\Android Studio\jbr` and `ANDROID_HOME` to `%LOCALAPPDATA%\Android\Sdk`.

| | |
|---|---|
| `.\gradlew test` | Tests that need no phone |
| `.\gradlew connectedDebugAndroidTest` | Tests on a connected phone or emulator |
| `.\gradlew lint` | Checks for typical mistakes |
| `.\gradlew :app:assembleRelease` | The small, fast version. The result is in `app\build\outputs\apk\release` |

## Windows app

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
cd windows\app
dotnet run --project src\PhoneWebcam.App
```

Without a phone at hand, `dotnet run --project src\PhoneWebcam.App -- --demo` shows the app with a simulated one. `src\PhoneWebcam.Simulator` is a simulated phone that speaks the real protocol: start it and connect to the address `127.0.0.1`. Its option `--help` lists everything it can do.

`dotnet test` runs all tests.

Without the next part, the app shows the picture in its window, but other programs do not find a camera.

## Virtual camera

You need Windows 11 and Visual Studio 2022, or its Build Tools, with **Desktop development with C++**. For Windows on ARM, add the component **MSVC v143 ARM64 build tools**.

In a *Developer PowerShell for VS 2022*:

```powershell
cd windows\virtual-camera
msbuild PhoneWebcam.VirtualCamera.sln -t:Restore,Build -p:RestorePackagesConfig=true -p:Configuration=Release -p:Platform=x64
```

`-p:Platform=ARM64` builds for Windows on ARM. How to try it without an installer is in its [README](../windows/virtual-camera/README.md).

## Installer

Build the virtual camera first, for ARM64 as well if the installer should support it. Then:

```powershell
dotnet build windows\installer
```

The result is `windows\installer\bin\OpenSource-Phone-Webcam-<version>.msi`. It contains the app, .NET and the camera, in English and German. While you work on it, `-p:DefaultCompressionLevel=none` saves a minute.

[`test-installer.ps1`](../windows/installer/test-installer.ps1) installs, updates, repairs and removes everything. It only runs on machines that exist for tests, because it deletes the settings of the user.

## Version number

All parts read it from the file [`VERSION`](../VERSION). How a version gets published is in [Publishing a version](releasing.md).
