# Task: build AnjScreen, a local screenshot and annotation app for Windows

You are building **AnjScreen**, a tray-based Windows 11 app for screenshots and annotation. A user presses a hotkey, drags a region and annotates it in place. Then they copy, save, or open the capture in an editor window. Every capture goes into a local history folder and stays editable after a restart. A second hotkey opens a screen color picker that copies colors as HEX, RGB or C#.

The workflow is modeled on Lightshot's fast path. Use an original name, icon and toolbar layout, and copy no Lightshot artwork or branding. Everything runs locally: no uploads, accounts or network calls.

---

## 0. Starting point and rules

**Repository state:**
- `AnjScreen.slnx` contains one project: `AnjScreen/AnjScreen.csproj`, targeting `net10.0-windows` with `UseWPF`, `Nullable` and `ImplicitUsings`.
- The project is the empty WPF template, with `MainWindow` and a `StartupUri`.
- The installed SDK is .NET 10.0.400. The IDE is Visual Studio 2026.

**House rules (mandatory; from `.claude/skills/wpf-house-rules`):**
- .NET 10, WPF, built-in Fluent theme.
- CommunityToolkit.Mvvm: `ObservableObject`, `[ObservableProperty]`, `[RelayCommand]`.
- Configure the Generic Host and DI in `App.xaml.cs`, with services behind interfaces.
- Folders: `Views/`, `ViewModels/`, `Services/`, `Models/` (you may add `Controls/`, `Interop/` and `Rendering/`).
- `XxxView` pairs with `XxxViewModel`.
- Code-behind holds pure UI code only. Mouse handling inside custom drawing controls counts as UI code.
- Use async/await for all I/O. Never block the UI thread.
- Colors, sizes and styles come only from resource dictionaries. Annotation colors chosen by the user are data, not styles.
- Build only the changed project, and fix all warnings. The bar is zero warnings.

Also read `.claude/skills/dotnet-wpf-modern/SKILL.md` for Host builder and MVVM patterns.

**Packages (keep the list short):**
- `CommunityToolkit.Mvvm`
- `Microsoft.Extensions.Hosting`
- `H.NotifyIcon.Wpf` for the tray icon. It gives a XAML context menu and MVVM bindings, and avoids pulling in WinForms.
- Tests: `xunit` (v3), `Xunit.StaFact` for tests that touch WPF imaging, and `Microsoft.NET.Test.Sdk`.
- Write P/Invoke by hand with `[LibraryImport]` in `Interop/`. A source generator (CsWin32) is also acceptable.

**Fluent theme:** merge `pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.xaml` in `App.xaml`. If you use `Application.ThemeMode` instead, it triggers the experimental-API diagnostic `WPF0001`. In that case, suppress the diagnostic explicitly and say why in a comment.

---

## 1. Reference analysis: Lightshot features, and what we take from them

| Lightshot feature | AnjScreen decision |
|---|---|
| `PrtScn` starts region capture (it replaces the Windows capture key) | **Keep.** Configurable hotkey, default `PrtScn`. |
| Dimmed screen, drag a region, the region's size is shown, handles to resize the selection | **Keep.** Also add arrow-key nudging and a pixel magnifier. |
| Toolbar after selection: pen, line, arrow, rectangle, marker (highlighter), text, color, undo | **Keep**, and add ellipse, a select/move tool, redo and layers. |
| `Ctrl+C` copies and closes; holding `Ctrl` while dragging copies on mouse-up | **Keep both.** Quick copy-on-release is Phase 4. |
| `Ctrl+S` saves without a dialog, to the last folder | **Change.** Every capture auto-saves to the history folder. `Ctrl+S` saves the current state there, and `Ctrl+Shift+S` is Save As (PNG/JPG/BMP). |
| `Ctrl+E` opens an *online* editor | **Change.** `Ctrl+E` opens the same document in a **local** editor window, with full layer editing. |
| `Ctrl+A` expands the selection to the full screen; `Esc` / `Ctrl+X` closes | **Keep.** `Ctrl+A` selects the monitor under the cursor. |
| `Ctrl+D` uploads and returns a short link; share to social networks; search similar images; print | **Out of scope.** The app stays local. |
| History lives in an online account gallery | **Change.** History is a local folder chosen in Settings, with a "Recent" tray submenu. |
| Formats: PNG, JPG, BMP | **Keep.** PNG is the default and the archive format. |
| (Not in Lightshot) | **Add:** standalone screen color picker with HEX/RGB/C# copy, a Settings window, and a start-with-Windows option. |

---

## 2. Framework decision: WPF (not WinForms)

| Concern | WinForms | WPF |
|---|---|---|
| Layered, editable annotations | You write immediate-mode GDI+ painting by hand, plus manual hit testing, selection handles, invalidation and z-order. | Retained visuals, a `Geometry` per annotation, built-in hit testing (`Geometry.FillContains` / `StrokeContains`), adorners for handles, and `RenderTransform` for zoom and pan. |
| Pixel-exact export | GDI+ `Graphics` on a `Bitmap`. This is simple. | `DrawingVisual` and `RenderTargetBitmap` at 96 DPI. With the same drawing code used on screen, output matches what the user sees. |
| One canvas in two windows (overlay and editor) | Possible, with a custom `Control`. | One `UserControl` and view model, bound to a shared document. |
| Settings and color picker UI with two-way binding | Manual event wiring. | Data binding with MVVM Toolkit, plus validation. |
| High DPI on mixed-scale monitors | Workable, but the per-monitor V2 scaling of WinForms controls is still uneven. | Per-monitor V2 is supported. Layout is in device-independent units (DIPs) and conversion is explicit. |
| Look and feel | Classic controls. | Built-in Fluent theme (light/dark), matching Windows 11. |
| Tray icon, global hotkeys, screen capture | `NotifyIcon` is native. Hotkeys and capture still need Win32. | `H.NotifyIcon.Wpf`. Hotkeys and capture need Win32 in both frameworks. |
| Existing project and team rules | Would need a new project. | Already scaffolded, and the house rules require WPF and MVVM. |

**Decision: WPF on .NET 10 LTS.** The annotation editor is the biggest and riskiest part, and retained visuals with geometry hit testing make it much simpler. WinForms would be simpler only for a capture-and-copy tool with no object editing.

The real WPF difficulty is mixed-DPI multi-monitor overlays (section 4.2). Isolate it behind a small interop and coordinate layer.

---

## 3. Architecture

```
AnjScreen/
  App.xaml(.cs)          Host builder, DI, single-instance guard, ShutdownMode=OnExplicitShutdown
  app.manifest           <dpiAwareness>PerMonitorV2</dpiAwareness>
  Interop/               NativeMethods (BitBlt, RegisterHotKey, monitors, DPI, cursor), HotkeyWindow (HwndSource)
  Models/                CaptureDocument, Annotation hierarchy, AnnotationStyle, RgbColor, AppSettings, ScreenLayout
  Services/              IScreenCaptureService, IHotkeyService, IClipboardService, ICaptureArchive,
                         ISettingsService, IColorFormatter, IAutostartService, IDialogService, ITrayService
  Rendering/             AnnotationRenderer (one drawing routine for screen AND export), DocumentExporter
  Editing/               UndoStack, commands (Add/Remove/Move/Restyle/Reorder/EditText/ToggleVisibility), Tool implementations
  Controls/              AnnotationCanvas (FrameworkElement hosting one DrawingVisual per annotation), SelectionAdorner,
                         ColorSwatchPicker, HotkeyBox, Magnifier
  ViewModels/            TrayViewModel, CaptureOverlayViewModel, EditorViewModel, AnnotationToolbarViewModel,
                         LayersViewModel, ColorPickerViewModel, ColorWindowViewModel, SettingsViewModel
  Views/                 CaptureOverlayView, EditorView, ColorPickerOverlayView, ColorView, SettingsView, TrayIconView
  Resources/             Colors.xaml, Sizes.xaml, Styles.xaml, Icons.xaml (vector icons), app.ico
AnjScreen.Tests/         xUnit tests (references the app project)
```

**Key design rules:**
- **The document is plain C#.** `CaptureDocument` holds the capture ID, created time, pixel width and height, the background image path, and an ordered `List<Annotation>`. Keep WPF types out of `Models/`; use your own `RgbColor`, `PointD` and `RectD`. Serialize with System.Text.Json polymorphism (`[JsonPolymorphic]` / `[JsonDerivedType]`) and a `"schemaVersion": 1` field.
- **Coordinates:** annotation geometry is stored in **source-image pixels**. The background `BitmapSource` is created at 96 DPI, so 1 image pixel = 1 DIP inside the canvas. Zoom is a `ScaleTransform` on the canvas host, and never changes stored data.
- **One renderer.** `AnnotationRenderer.Draw(DrawingContext, Annotation)` is used both by the canvas (one `DrawingVisual` per visible annotation) and by the exporter. The exporter draws the background plus visible annotations, in z-order, into a fresh `DrawingVisual`, then into `RenderTargetBitmap(width, height, 96, 96)`. Selection handles, the in-place text box and hover effects live in the adorner layer, so they can never reach an export.
- **Undo** is a per-document command stack shared by the overlay and the editor. One mouse drag, or one text-edit session, is one command. Closing the overlay and opening the editor hands over the same `CaptureDocument` and `UndoStack` instances.
- **Saves** go through `ICaptureArchive`, which queues writes per document, debounces edits (about 500 ms) and flushes on close or handoff.

---

## 4. Functional requirements

### 4.1 Tray shell and app lifecycle
- No main window. Remove `MainWindow` and `StartupUri`, and start from `App.OnStartup` through the host.
- **Single instance:** use a named mutex. A second launch tells the running instance to show the tray balloon "AnjScreen is already running", then exits.
- **Tray menu:** Capture region · Capture full screen · Pick screen color · Recent captures ▸ (last 10, plus "Open capture folder") · Open image… · Settings · Exit. A double-click on the tray icon starts a region capture.
- **Exit:** unregister hotkeys, flush pending saves, and dispose the tray icon.

### 4.2 Region capture overlay
- **Freeze first:** when the hotkey fires, capture the whole virtual screen once with GDI `BitBlt` (`SRCCOPY | CAPTUREBLT`) from the screen DC, *before* showing any UI. Do the selection, magnifier and crop on this frozen bitmap.
- **Per-monitor overlays:** show one borderless, topmost, non-taskbar overlay window per monitor. Place each with `SetWindowPos` at that monitor's physical bounds. Each displays its slice of the frozen bitmap, so a single WPF window never spans monitors with different scale factors.
- **Shared selection:** keep the selection rectangle in **physical virtual-screen pixels**; it may have a negative origin. All overlays render their intersection of it. Convert mouse input with `Visual.PointToScreen`, which returns physical pixels, so a drag can cross monitors.
- **Drawing the overlay:** dim outside the selection, draw a crosshair before dragging, and show a live size label ("640 × 360", in physical px) next to the selection. A magnifier near the cursor shows about 15×15 pixels nearest-neighbor, with the center pixel's HEX value.
- **Mouse:** drag in any direction. After release, the selection shows 8 resize handles and can be moved by dragging inside it while the Select tool is active.
- **Keyboard:** arrow keys move the selection 1 px (Shift + arrows: 10 px). Ctrl+arrows resize it. `Ctrl+A` selects the whole monitor under the cursor.
- **Cancel:** `Esc` or `Ctrl+X` before a valid selection returns to idle and **writes nothing**. A zero-area click also cancels.
- **On release** of a valid region, crop from the frozen bitmap, create the `CaptureDocument` and **immediately archive `original.png`** (section 4.5). Then show the annotation toolbar (vertical, next to the selection) and the action bar (horizontal, below or above it). Both bars flip and clamp to stay fully on screen near the edges of the screen and monitor.
- **Action bar:**

  | Action | Shortcut | Result |
  |---|---|---|
  | Copy | `Ctrl+C` | Copy the flattened image, then close the overlay. |
  | Save | `Ctrl+S` | Save the current state to the archive, and keep editing. |
  | Save As… | `Ctrl+Shift+S` | Export PNG/JPG/BMP to a chosen path. |
  | Open in editor | `Ctrl+E` | Open the editor and close the overlay. |
  | Undo / Redo | `Ctrl+Z` / `Ctrl+Y` | Undo or redo the last edit. |
  | Close | `Esc` | Close the overlay. Completed edits are kept and saved. |

- **Esc in the middle of an action:** while a text box is open or a drag is in progress, the first `Esc` cancels only that in-progress action.
- **Quick copy (Phase 4):** if `Ctrl` is held when the drag starts, copy on release and close immediately (the capture is still archived).
- **No overlay UI in the image:** the dimming, borders, handles, size label, magnifier, toolbars and cursor must never appear in a copied or saved image.
- **Full-screen capture** (tray item, plus an optional hotkey) archives the monitor under the cursor and copies it, with no overlay.
- **One capture at a time:** don't start a second capture while an overlay is open.
- **Known Windows 11 conflict:** the "Use the Print screen key to open screen capture" setting (Settings → Accessibility → Keyboard) can take `PrtScn`. If registration fails or never fires, the Settings window must say so and offer an "Open Windows keyboard settings" link (`ms-settings:easeofaccess-keyboard`).

### 4.3 Annotation tools and layers
- **Tools:**
  - **Select** (`V`)
  - **Pen** (`P`): freehand. Smooth the points, for example by skipping points closer than 1.5 px.
  - **Line** (`L`)
  - **Arrow** (`A`): filled head, scaled by thickness.
  - **Rectangle** (`R`)
  - **Ellipse** (`O`)
  - **Highlighter** (`H`): a translucent marker stroke at about 40% opacity.
  - **Text** (`T`): multiline, with an optional semi-transparent background.
  - Holding `Shift` constrains lines and arrows to 45°, and makes squares and circles.
- **Style controls:**
  - A color swatch row (8 presets, plus "More…", which opens the shared color control from section 4.6).
  - Thickness in 3 presets plus a slider. Font size applies to text.
  - With an object selected, style changes restyle that object, as an undoable command. With nothing selected, they set the defaults for the next object.
- **Layers:** each annotation is its own layer. The background image is locked and is not a layer.
- **Annotation data:** each annotation stores:
  - `Id` (a GUID)
  - `Type`
  - its geometry in source pixels: points for pen and highlighter, endpoints for lines and arrows, a rectangle for rectangles, ellipses and text boxes
  - `Style` (color, thickness, opacity, font size)
  - `IsVisible`, and its z-order (the list order)
  - for text: the text itself, never a rendered bitmap
- **Editing:**
  - Click to select the topmost visible object under the cursor.
  - Drag to move it, and use handles to resize rectangles, ellipses and text, or to move line and arrow endpoints.
  - Double-click text to edit it. `Delete` removes the selection.
  - `Ctrl+]` and `Ctrl+[` bring the selection forward or send it backward.
- **Undo granularity:** one pen stroke, drag, resize or text-edit session is exactly **one** undo step.
- **Clipboard keys in text:** while the in-place text box has focus, `Ctrl+C/V/X/Z/A` act on the text, not on the image.

### 4.4 Editor window
- A normal, resizable window. It hosts the **same** `AnnotationCanvas` and toolbar, plus:
  - zoom in or out (`Ctrl+wheel`, `Ctrl+=`/`Ctrl+-`)
  - 100% (`Ctrl+0`), and fit to window
  - pan with the scroll bars, the middle button, or `Space`+drag
- **Layers panel** (right side): one row per annotation, showing a type icon, a short label (or a text snippet) and a visibility toggle. Selecting a row selects the object, even when it is hidden behind others. Up and Down buttons, or drag and drop, reorder the rows. Every action here is undoable.
- **Menu or command bar:** Open image… · Save (`Ctrl+S`) · Save As… · Copy (`Ctrl+C`) · Undo · Redo · Open capture folder.
- **Opening files:**
  - Opening an archived capture restores its editable layers.
  - Opening any other PNG/JPG/BMP creates a new archived document with that image as its background.
- **Window rules:**
  - Only one writable editor per capture. Opening an already-open capture activates the existing window.
  - Closing the editor flushes saves, with no "unsaved changes" prompt because edits auto-save.

### 4.5 Local archive (history folder)
- **Default folder:** `%USERPROFILE%\Pictures\AnjScreen` (`Environment.SpecialFolder.MyPictures`). The folder is configurable.
- **Layout:** PNGs are directly visible in Explorer, and the editable data sits beside them:
  ```
  AnjScreen\
    2026-12-11_093512_7f3a.png                ← latest flattened image (what users browse)
    .anjscreen\                               ← hidden folder
      2026-12-11_093512_7f3a\
        original.png                          ← immutable cropped capture, never rewritten
        capture.json                          ← editable document (schemaVersion, size, created, annotations)
  ```
- **Naming:** `yyyy-MM-dd_HHmmss_<4 random hex>`. On a collision, generate a new suffix.
- **Writing a new capture:**
  - Write it to a temp folder, then move it into place.
  - Update files by writing `*.tmp` and then calling `File.Move(..., overwrite: true)`.
  - `original.png` plus `capture.json` are authoritative. If the flattened PNG is missing or older, regenerate it on load.
- **Entries per capture:** each capture creates exactly one entry. Copy, the editor handoff and repeated saves update that entry and never create new ones. Save As writes an extra file at the chosen path, and refuses to overwrite anything inside `.anjscreen\`.
- **Recent list:** "Recent captures" reads the newest 10 entries from the *current* folder. If the folder changes, the new folder is used for future captures, and an open document keeps saving to its own location.
- **Errors:**
  - If a write fails (access denied, disk full), keep the document in memory.
  - Show a non-blocking error with the path and two choices: **Retry** or **Choose another folder**.
  - Copy still works while saving is failing.
  - Never report a save as successful before the write has completed.

### 4.6 Screen color picker
- **Start:** by hotkey (default `Ctrl+Alt+P`) or from the tray, while any other app has focus. Freeze the screen first, exactly as for capture, and show per-monitor overlays with **no dimming**.
- **Magnifier:** follows the cursor with a nearest-neighbor pixel grid (about 11×11 at 10×), a center-pixel marker, a live swatch and the HEX value. Arrow keys move the cursor 1 px.
- **Picking:** a click samples the pixel. `Esc` cancels.
- **No history:** the picker never creates archive entries.
- **Color window:** after sampling, a small topmost window shows:
  - the **original** sample swatch and an **edited** swatch
  - a HEX box, and R, G and B numeric boxes (0–255) with sliders. Optionally add an HSV/HSL square, for example a hue slider plus a saturation/value square.
  - Editing any field updates all the others and the preview.
  - Invalid input gets a red border, and the last valid color is kept.
  - Use the same control for the annotation "More…" color button.
- **Copy buttons:** plain text, for opaque 8-bit RGB. Example values are for R=51, G=102, B=204:

  | Button | Output |
  |---|---|
  | HEX | `#3366CC` |
  | RGB | `rgb(51, 102, 204)` |
  | C# WinForms | `Color.FromArgb(51, 102, 204)` |
  | C# WPF | `Color.FromRgb(51, 102, 204)` |

  - After sampling, the format chosen in Settings is copied to the clipboard automatically. This is configurable, and can be off.
  - The window has a "Pick again" button.
- **HEX parsing:** accept `#RGB`, `#RRGGBB`, and the same without `#`, case-insensitively.

### 4.7 Settings window
- **Sections:**
  - **General:**
    - Start with Windows (HKCU `...\Run` value)
    - Theme: System / Light / Dark
    - Play a sound or show a toast after save
  - **Capture:**
    - History folder (Browse… / Open)
    - Show magnifier
    - Default Save As format (PNG/JPG/BMP) and JPG quality
  - **Hotkeys:** region capture (`PrtScn`), full-screen capture (`Shift+PrtScn`) and color picker (`Ctrl+Alt+P`).
    - Use a `HotkeyBox` that records a key combination.
    - Validate each hotkey by test-registering it, and show "In use by another app" when registration fails.
    - Each hotkey can also be cleared.
  - **Annotation defaults:** color, thickness and font size.
  - **Color picker:** copy format, and auto-copy on pick.
- **OK / Apply / Cancel:** these behave as usual. Validate folder write access and hotkeys before committing; invalid settings are never saved.
- **Storage:** `%LOCALAPPDATA%\AnjScreen\settings.json`, written atomically. Restore the settings on startup, and fall back to defaults if the file is corrupt (log the problem; don't crash).

### 4.8 Clipboard and Windows details
- **Clipboard:**
  - Set both a `PNG` data format (as a stream) and a standard bitmap (`DataFormats.Bitmap` / DIB) in a single `DataObject`, so Paint, Office, browsers and chat apps all accept it.
  - Use the UI (STA) thread.
  - Retry about 5 times, 50 ms apart, on `COMException` / `CLIPBRD_E_CANT_OPEN`. If copying still fails, keep the overlay open and show an error.
- **Hotkeys:** use `RegisterHotKey` with `MOD_NOREPEAT` on a message-only `HwndSource`, and unregister on exit or when settings change.
- **DPI:** declare `PerMonitorV2` in `app.manifest`.
  - Keep three coordinate spaces distinct, with typed helpers: **physical virtual-screen px** (signed), **window DIPs** (per monitor), and **image px** (crop-relative).
  - Use each monitor's own DPI (`GetDpiForMonitor`), never the primary monitor's scale for the whole desktop.
- **Out of scope for v1:** HDR-correct capture, capturing the cursor, video recording and OCR. Document these limits in the README.

---

## 5. Implementation phases

Work in this order. At the end of each phase, build with zero warnings, run the tests, manually verify that phase's checks, and record the results in `docs/VERIFICATION.md`.

1. **Phase 1, skeleton:** Host + DI, Fluent theme, manifest, tray icon and menu, single instance, the settings service with JSON persistence, the hotkey service, and the test project.
2. **Phase 2, vertical slice (single monitor is enough):**
   - hotkey → freeze → overlay → drag → archive original
   - Rectangle tool → `Ctrl+C` → paste into Paint
   - restart → Recent captures → editor → move the rectangle → save
   - Get this working fully before adding more tools.
3. **Phase 3, editing:**
   - all tools and the Select tool with handles
   - styles, undo/redo and the layers panel
   - editor zoom and pan, Save As, and open image
   - the shared overlay-to-editor undo handoff
4. **Phase 4, color picker:** the picker overlay, the color window, formatter and parser, and copy buttons.
5. **Phase 5, settings and hardening:**
   - the full Settings window, hotkey conflict handling and autostart
   - multi-monitor and mixed DPI, including negative-origin monitors
   - storage-failure recovery, and Ctrl-drag quick copy
6. **Phase 6, stretch (only if 1–5 pass):**
   - Pixelate/blur tool (computed from `original.png`)
   - numbered step badges
   - crop in the editor
   - a thumbnail history window

---

## 6. Automated tests (`AnjScreen.Tests`)

- **Coordinates:** convert physical, DIP and image coordinates on synthetic monitor layouts: 100% + 150%, a monitor left of or above the primary (negative origin), and a selection crossing a boundary.
- **Colors:** the formatter's exact output strings (the table in section 4.6), HEX parsing (valid, short and invalid forms) and channel clamping.
- **Document:** a JSON round-trip of every annotation type, preserving order, visibility, text, points, style and schema version.
- **Undo:** add, move, restyle, reorder, toggle visibility and edit text, followed by undo and redo. One pen stroke must equal one undo step.
- **Archive:**
  - name generation, and collisions
  - new capture → exactly one entry
  - repeated saves → still one entry
  - a missing flattened PNG is regenerated
  - Save As into `.anjscreen\` is refused
  - a simulated write failure leaves earlier files intact
- **Rendering (`[StaFact]`):** export a 200×100 document containing a red rectangle at known coordinates. Check the output size and sample pixels, and confirm that hidden layers are not drawn.
- **Settings:** a round-trip, and a corrupt file falls back to defaults.

---

## 7. Manual acceptance checks (record actual results in `docs/VERIFICATION.md`)

| # | Check | Pass when |
|---|---|---|
| 1 | Everyday capture | Drag a region, add an arrow and text, `Ctrl+C`, paste into Paint. The image matches the region and the annotations, with no UI elements. Exactly one new history entry exists. |
| 2 | Persistence | Capture, then press Esc. Both the PNG and the editable capture reopen. Add overlapping objects, hide one, reorder the others, exit the app, and restart it. Order, visibility, text editability and the original pixels are all preserved. |
| 3 | Editor handoff | Draw in the overlay, then `Ctrl+E`. Undo and redo the overlay drawing in the editor, zoom to 200%, and Save As. The export is at the source resolution and matches the overlay. |
| 4 | DPI and multi-monitor | On monitors at 100% and 150%, one of them left of or above the primary, capture a known 200×100 physical-px area, and repeat across the monitor boundary. The PNG dimensions and reference pixels are correct. |
| 5 | Color picker | Sample a known `#3366CC` patch. All four copy strings match section 4.6. Set B=0, and get `#336600` and `rgb(51, 102, 0)`. Cancel a fresh picker session: the history folder is unchanged. |
| 6 | Settings and failures | Change the folder and the hotkeys, then restart: both persist. Assign a hotkey that is already in use: Settings reports the conflict. Choose a read-only folder: a capture can still be copied and then saved after choosing another folder, and the earlier saved version still opens. |
| 7 | Cancel and identity | Cancel before mouse-up (no files written), then make two quick captures. There are exactly two distinct entries. Copy, `Ctrl+E` and repeated saves add none. |

Mark checks that need hardware you don't have (for example a second monitor at a different scale) as **"not verified, needs physical setup"**. Never mark them as passed.

---

## 8. Deliverables

- A working `AnjScreen.slnx` with `AnjScreen` and `AnjScreen.Tests`. `dotnet build` gives 0 warnings and 0 errors, and `dotnet test` is green.
- `README.md`: what the app does, how to build and run it, every shortcut, where files are stored, and known limitations (HDR, the `PrtScn` Windows setting).
- `docs/VERIFICATION.md`: each check in section 7, with the date, setup (monitors and scales), the result, and notes.
- An original vector app icon and tray icon in `Resources/`.
