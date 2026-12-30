# Security

A camera and a microphone are a matter of trust. How this project protects them is described in [Privacy and security](docs/privacy.md).

## Reporting a vulnerability

**Please do not open a public issue.** Use the private way instead: **Security** tab of this repository, then [**Report a vulnerability**](https://github.com/IchPity/opensource-phone-webcam/security/advisories/new).

Tell us what an attacker could do, how to reproduce it, and which version or commit you looked at. This project is maintained by volunteers in their free time, so there is no guaranteed response time, but security problems come first.

Fixes go into the newest version only.

## What matters most

- Seeing or hearing somebody without their permission, or switching on the camera or the microphone from outside
- Pairing and encryption
- Data from the network or from other programs that is read by our code, above all the virtual camera, which runs in a Windows service
- The installer, which runs with administrator rights
