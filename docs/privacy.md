# Privacy and security

**In short:** picture and sound go from your phone to your own PC, encrypted, and nowhere else. There is no account, no cloud, no advertising and no statistics about you. Nothing is recorded.

## Who can switch on the camera and the microphone

- Nothing runs until you **switch on** the webcam in the app on the phone. When you switch it off, it is off at once.
- Only a PC that you have **paired** can ask for the picture. Pairing only works while the app is open on the screen of the phone and you agree.
- The **microphone** is off by default, and only you can switch it on, on the phone.
- The camera only runs while a program on the PC uses it or the window of our program shows the picture. You can change that in the settings on the PC.
- While the webcam is switched on, the phone shows a notification. Android also shows its own sign whenever the camera or the microphone is in use.
- You can remove a paired PC on the phone at any time. It then has to ask again.

## What is stored

| Where | What |
|---|---|
| On the phone | Your settings, the names and fingerprints of the paired PCs, and a key that never leaves the key store of Android |
| On the PC, in `%LOCALAPPDATA%\OpenSourcePhoneWebcam` | Your settings and the paired phones, with name, model, last address in the network and serial number for the cable. A log and, after a crash, a report. If you use the cable, also the tool *adb* |
| On the PC, in the key store of Windows | A key of its own for each user, which cannot be exported |

Pictures and sound are never stored. The log contains no names and addresses, and it is never sent by itself. Removing the program or the app also removes this data. On the PC this applies to the user who removes it.

## What goes over the network

- **Between phone and PC:** picture, sound and settings, always encrypted, over the cable as well.
- **In your Wi-Fi:** if you allow Wi-Fi in the app, the phone announces itself while the webcam is on, so that the PC finds it. Everybody in the same Wi-Fi can see its name then, but not the picture. If you do not allow Wi-Fi, the phone cannot be reached over the network at all.
- **To the internet:** only two downloads, and only after you agree: *adb* from Google for the cable, and the driver *VB-CABLE* from VB-Audio for the microphone. Both then follow the terms of their makers.

## How the connection is protected

- Everything goes through **TLS** 1.3, or 1.2 on older phones. Phone and PC each have a certificate of their own and only talk to a certificate they know from pairing.
- **Pairing** makes sure that nobody sits in between. Either the phone scans a QR code from the screen of the PC, which is valid once and for five minutes. Or both show a number with six digits, and you compare them.
- The phone answers one PC at a time. A PC that is not paired can do nothing but ask for it.
- **On the PC**, the picture gets to the virtual camera through a channel that only your user account and the camera service of Windows may open.

The exact rules are in the [phone protocol](../protocol/PROTOCOL.md) and the [frame pipe](../protocol/FRAME-PIPE.md).

## What this cannot protect you from

- **Other programs on your PC** see the picture as soon as they use the camera, as with every webcam. Windows shows which programs do that under **Settings > Privacy & security > Camera**.
- **USB debugging** gives a PC that you have allowed far-reaching access to the phone. Only allow your own PC, and switch it off if you do not need it. Wi-Fi works without it.
- **The source of your download.** Only take the programs from the [release page](https://github.com/IchPity/opensource-phone-webcam/releases) of this project.

Found a hole? Please [report it privately](../SECURITY.md).
