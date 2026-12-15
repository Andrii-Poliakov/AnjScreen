# Repository Guidelines

## Projects and Windows commands

AnjScreen is a C# WPF tray app. The startup project is `AnjScreen/AnjScreen.csproj`. Its `App.xaml.cs` configures the host and services. Both the app and `AnjScreen.Tests` target `net10.0-windows`. On Windows 10 or 11 with the .NET 10 SDK, run these commands from the solution root. The repository uses the .NET CLI directly.

| Command | Purpose |
| --- | --- |
| `dotnet build AnjScreen/AnjScreen.csproj` | Build the app during development. Resolve all warnings. |
| `dotnet build AnjScreen.slnx` | Build both projects. |
| `dotnet test --solution AnjScreen.slnx` | Run xUnit v3 tests with Microsoft.Testing.Platform, selected by `global.json`. |
| `dotnet run --project AnjScreen` | Start the app in the notification area. |

## Feature ownership

Paths below are relative to `AnjScreen/`.

| Feature | Implementation |
| --- | --- |
| Screen capture | `Services/ScreenCaptureService.cs` captures the virtual desktop. `Services/CaptureCoordinator.cs` opens one overlay per monitor. |
| Selection overlay | `Views/CaptureOverlayView.xaml` and its code-behind handle display and input. `ViewModels/CaptureOverlayViewModel.cs` shares the selection in physical screen pixels. `CoordinateMapper` in `Models/ScreenLayout.cs` converts between screen, window, and image coordinates. |
| Annotation editing | `Controls/AnnotationCanvas.cs` handles drawing gestures. `Editing/DocumentSession.cs` manages edits and undo in source-image coordinates. |
| Clipboard and file export | `Services/ExportService.cs` uses `Rendering/DocumentExporter.cs` to flatten visible annotations. `Services/ClipboardService.cs` writes the bitmap to the clipboard. |
| Settings | `Views/SettingsView.xaml` binds to `ViewModels/SettingsViewModel.cs`. `Services/SettingsService.cs` persists `Models/AppSettings.cs` values. |

## Contributor conventions

Use four spaces, file-scoped C# namespaces, and paired `XxxView` and `XxxViewModel` names. Follow the [WPF house rules](.claude/skills/wpf-house-rules/SKILL.md). Add regression cases in `AnjScreen.Tests/*Tests.cs`. Use `[WpfFact]` for tests that need a WPF dispatcher.

## Manual verification for coordinates and export

1. Set the primary monitor to 100% and a monitor to its left to 150%, giving it a negative X origin. Display a grid with recognizable corner marks at known physical pixel positions.
2. Capture a known 200 × 100 pixel region on each display, then one straddling the boundary. Check the selection label, exported dimensions, and corner marks for each capture.
3. On the boundary capture, draw arrows to grid intersections on both sides. Open the editor with Ctrl+E, change zoom, save as PNG, and copy with Ctrl+C. Inspect the PNG and pasted bitmap at actual size. Both should measure 200 × 100 pixels with arrow tips on the same intersections.
4. Record scales, layout, and results in `docs/VERIFICATION.md`. **Unverified on hardware:** the log covers two 100% displays. The 100%/150% layout has synthetic coordinate tests only.

Use imperative commit subjects. In PRs, describe the behavior change, report checks and gaps, and include screenshots for visible changes.
