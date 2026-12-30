# Contributing

Thank you for helping. You do not have to be a programmer: a report from a phone that nobody has tried yet is worth a lot.

## Reporting a problem

[Open an issue](https://github.com/IchPity/opensource-phone-webcam/issues) and tell us:

- what you did, what you expected and what happened,
- the model of the phone and its Android version, the version of Windows, and whether you use the cable or Wi-Fi,
- the log, if the problem is on the PC: **Settings > Open folder with logs**. It contains no names and addresses, but look through it before you send it.

Please leave out faces, names and addresses in screenshots. Security problems do not belong in an issue: see [SECURITY.md](SECURITY.md).

## Changing the code

1. For anything bigger than a small fix, open an issue first, so that nobody works for nothing.
2. [Build it](docs/building.md) and look at the [architecture](docs/architecture.md).
3. Make your change in a branch, with a test if it changes what the program does. One pull request, one topic.
4. Say in the pull request what changed and how you tried it. GitHub then builds and tests everything.

What to look out for:

- **Between phone and PC, the documents in [`protocol`](protocol) decide.** Change them first, then both sides. The test vectors there keep the two sides equal.
- **User texts** are in English and German and follow the [words we have agreed on](assets/README.md#words). If you only speak one of the two, say so in the pull request.
- **Simple code.** Follow the style of the file you are in. Code, comments and commit messages are in English.
- **New libraries** only if they save real work, are maintained, and are under MIT, Apache 2.0 or BSD. Add them to the [notices](THIRD-PARTY-NOTICES.md).
- **Never commit** keys, passwords, recordings or personal data.

Be kind to each other. By contributing you agree that your work is under the [MIT License](LICENSE).
