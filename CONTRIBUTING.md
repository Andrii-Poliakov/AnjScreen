# Contributing to AnjScreen

Thanks for helping. Bug reports, ideas and pull requests are welcome.

## Before you start

- For anything larger than a small fix, open an issue first so we can agree on the approach.
- You need Windows 10 or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Visual Studio 2026 or any editor works.

## Build and test

```powershell
dotnet build AnjScreen.slnx
dotnet test --solution AnjScreen.slnx
dotnet run --project AnjScreen
```

The build must have no warnings, and all tests must pass.

## Conventions

[AGENTS.md](AGENTS.md) lists where each feature lives and the coding conventions; [the WPF house rules](.claude/skills/wpf-house-rules/SKILL.md) cover MVVM, dependency injection and resources. In short:

- MVVM with CommunityToolkit.Mvvm; no logic in code-behind except pure view code.
- Colors, sizes and styles come from the resource dictionaries in `AnjScreen/Resources`.
- Async I/O only; never block the UI thread.
- Add regression tests in `AnjScreen.Tests/*Tests.cs`, with `[WpfFact]` when a test needs a WPF dispatcher.

## Pull requests

- Use an imperative commit subject, e.g. "Add HSL copy format".
- Describe the behavior change, what you checked and what you couldn't, and attach screenshots for visible changes.
- Changes to capture coordinates or export should follow the manual check in [AGENTS.md](AGENTS.md) and record the result in [docs/VERIFICATION.md](docs/VERIFICATION.md).

By contributing, you agree that your contribution is licensed under the [MIT License](LICENSE).
