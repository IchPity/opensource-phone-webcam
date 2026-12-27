# Contributing to OpenSource Phone Webcam

Thank you for your interest. The project is in **Planning / Pre-Development**, so the most useful contributions right now are ideas, research and feedback.

## Ways to help

- Review the architecture in the [README](README.md) and point out risks.
- Share experience with `MFCreateVirtualCamera`, USB transports or low-latency video.
- Report which cameras, resolutions and frame rates your phone exposes to apps.

## Reporting issues

Describe what you expected and what happened. Include phone model, Android version, Windows build and connection type. Remove faces, names and network details from screenshots and logs. For security problems, follow [SECURITY.md](SECURITY.md) instead of opening a public issue.

## Proposing changes

1. Open an issue first for anything larger than a small fix.
2. Fork the repository and create a branch such as `feature/usb-transport` or `fix/readme-typo`.
3. Keep each pull request focused on one topic.
4. Describe what changed and how you tested it.

## Code guidelines (once development starts)

- Kotlin: official [Kotlin coding conventions](https://kotlinlang.org/docs/coding-conventions.html).
- C#: standard [.NET coding conventions](https://learn.microsoft.com/dotnet/csharp/fundamentals/coding-style/coding-conventions).
- C++: [C++ Core Guidelines](https://isocpp.github.io/CppCoreGuidelines/CppCoreGuidelines).
- Changes to the protocol must update its specification.
- Code, comments and commit messages are written in English.
- Never commit signing keys, certificates or captured video.

## Commit messages

Use short, imperative messages, for example `Add protocol version check`.

## Conduct

Be respectful and constructive. Harassment or discrimination is not tolerated.

## License of contributions

By contributing, you agree that your work is licensed under the [MIT License](LICENSE).
