# User guide

[Auf Deutsch](user-guide.de.md)

You set everything up once, which takes about five minutes. After that you only switch on the app on the phone.

## What you need

- A PC with **Windows 11** and an Intel or AMD processor. Windows 10 has no way to add a camera without a driver, and PCs with an ARM processor, for example Snapdragon, do not work yet.
- A phone with **Android 8 or newer**.
- A USB cable that transfers data, or a Wi-Fi that both devices are in. Some cables only charge.

## 1. Install the program on the PC

1. Download the file that ends in `.msi` from the [download page](https://github.com/IchPity/opensource-phone-webcam/releases/latest) and open it.
2. Windows may say **Windows protected your PC**. It does this with every program that few people have downloaded and that has no paid certificate. Click **More info** and then **Run anyway**.
3. Follow the steps. Windows asks for permission to make changes, because a camera has to be set up for the whole PC.

## 2. Install the app on the phone

1. Start **OpenSource Phone Webcam** on the PC and click **Set up a phone**. It shows a QR code.
2. Scan it with the camera of the phone. The download page opens. Download the file that ends in `.apk` and open it.
3. Android asks whether your browser may install apps. Allow it: the app is not in the Play Store.

If Android refuses to install the app because its developer is not verified, see [Help](#android-does-not-install-the-app).

## 3. Connect

The program on the PC guides you through both ways.

| | By cable | Over Wi-Fi |
|---|---|---|
| Good for | A fixed place, the most reliable picture | Placing the phone freely |
| Setting up | A setting on the phone, once | Scanning a QR code, once |
| Battery | Charges | Runs empty in long calls |

**By cable:** the phone needs a setting called *USB debugging*. The app on the phone shows you where it is: page **PC**, **Show me how**. When you plug in the cable, the phone asks **Allow USB debugging?**. Tap **Allow**. The program on the PC also needs a small tool from Google called *adb*, which it downloads after asking you.

**Over Wi-Fi:** switch on **Allow Wi-Fi** on the page **PC** on the phone, tap **Scan QR code**, and hold the phone in front of the code on the PC.

If both devices show a number, compare them. Only allow the connection if they are the same.

## 4. Use it in your programs

Open the video settings of Teams, Zoom, OBS or your browser and choose this camera:

> **OpenSource Phone Webcam (Windows Virtual Camera)**

Windows adds the text in brackets. If a program was already open during the installation, close it completely and start it again.

The phone only switches on its camera while a program uses it or while you see the picture on the PC. If the phone is not connected, programs show a still picture that says so.

## 5. Use the phone as a microphone

This is optional. The picture works without it.

Windows accepts a microphone only from a driver. We use **VB-CABLE** by VB-Audio ([www.vb-cable.com](https://www.vb-cable.com)). It is not part of this project. It is donationware and all participations are welcome: free at home, a license is due at work.

1. Click **Set up the microphone** in the program on the PC. It downloads the driver from its maker and starts the maker's setup. Windows asks for permission to make changes.
2. Click **Install Driver** there, and restart the PC if you are asked to.
3. Switch on **Microphone** in the app on the phone. Nobody else can do that, not even your PC.
4. Choose this microphone in your video program:

> **CABLE Output (VB-Audio Virtual Cable)**

If you do not hear anything from your PC afterwards, Windows has chosen the new device as your speakers. Click the speaker symbol next to the clock, then the arrow next to the volume, and choose your speakers again.

## Placing the phone

**The phone can lie any way you like.** Upright, on its side, upside down: the picture on the PC stays upright. Put it at eye level, with a window or a lamp in front of you and not behind you. The cameras on the back give a better picture than the one next to the screen.

You choose how the picture behaves on the page **Position** on the phone, or on the PC:

| Setting | What it does |
|---|---|
| **Automatic** | Turns the picture when you turn the phone |
| **Always level** | Also keeps the picture level while the phone leans at an angle, for example against a cup |
| **Fixed** | Keeps one position. Choose it if the phone lies flat, for example under a stand that looks down at your desk, because then it cannot feel which way is up |

The positions are named after the **charging port**. On the phone, left and right are meant as you look at its screen. On the PC you see the phone from the other side, as when you look into its camera.

If the picture does not have the right shape, **Fit the picture** decides what happens: **Fill** cuts off the edges, **Show all** adds black borders, and **Soft border** adds blurred ones.

**Dim screen** saves battery while the camera keeps running.

## Help

### The phone does not appear on the PC by cable

- Is the webcam switched on in the app on the phone?
- Unplug the cable, plug it in again, and look at the phone: it may be waiting for your answer to **Allow USB debugging?**
- Try another cable. Many cables only charge.
- A few phones need a driver from their maker on Windows. Google has a [list](https://developer.android.com/studio/run/oem-usb#Drivers).

### The phone does not appear over Wi-Fi

- Both devices have to be in the same Wi-Fi. A guest Wi-Fi often keeps devices apart, and so do many networks in schools, companies and hotels.
- **This PC blocks the connection** usually means a VPN. Many VPN programs block the local network. Pause it, or look in its settings for something like *Allow local network*. The cable always works.
- If only the search fails, type in the address: it is on the page **PC** in the app, and on the PC under **Phones**.

### Programs do not find the camera, or it is blocked

Open **Settings > Privacy & security > Camera** in Windows and switch on **Camera access** and **Let desktop apps access your camera**. Then start the program again.

On editions of Windows with an **N** in the name, first install the *Media Feature Pack* under **Settings > System > Optional features**.

### The camera is in use

- On the **phone**, only one app can use the camera. Close the other one.
- On the **PC**, several programs can use this camera at the same time.

### The picture is choppy or late

Use the cable, or go closer to the router. HD with 30 pictures per second is right for video calls. More needs a faster connection and warms up the phone.

### Nobody hears you

- Is the microphone switched on in the app on the phone?
- Is **CABLE Output** chosen as the microphone in the video program, and not as the speaker?
- Open **Settings > Privacy & security > Microphone** in Windows and switch on **Microphone access** and **Let desktop apps access your microphone**.
- During a phone call, Android gives the microphone to the call. It comes back by itself.

### The phone gets hot

Take off its case, keep it out of the sun, and choose HD with 30 pictures per second. If it gets too hot, the camera pauses and continues by itself later.

### Android does not install the app

From 2027 on, Android only installs apps from developers who have registered with Google, unless you allow other apps as well. This is a [setting for experienced users](https://developer.android.com/developer-verification) with a waiting time of one day. The app can also be [installed from a PC with adb](https://developer.android.com/tools/adb#move).

## Updating and removing

**Update:** download the new files and open them, as the first time. All settings and paired phones stay.

**Remove:** on the PC under **Settings > Apps > Installed apps**. This also deletes your settings and paired phones. If other people have used the program with their own Windows account on this PC, their settings stay in the folder `%LOCALAPPDATA%\OpenSourcePhoneWebcam` of their account. The driver for the microphone stays, because other programs may use it. If you do not need it any more, remove **VBCABLE, The Virtual Audio Cable** in the same list: its setup opens, click **Remove Driver** there and restart the PC.

On the phone, uninstall the app as any other. If you do not need *USB debugging* for anything else, switch it off again.

## Something else is wrong

[Report it on GitHub](https://github.com/IchPity/opensource-phone-webcam/issues), with the model of your phone and the version of Windows. In the program on the PC, **Settings > Open folder with logs** shows a log that helps to find the reason. It stays on your PC until you send it, so look through it first.
