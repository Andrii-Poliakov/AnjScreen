# Verification log

## Setup

| Item | Value |
|---|---|
| Date | 2026-12-11 |
| OS | Windows 11 Pro 10.0.26300 |
| SDK | .NET 10.0.400 |
| Monitors | DISPLAY1 at (-1920, 0), 1920×1080, 100%, left of the primary (negative origin) · DISPLAY2 at (0, 0), 1920×1080, 100%, primary |
| Other screen tools running | Lightshot and Snipping Tool |

"Automated end-to-end" below means a PowerShell script that starts the real app and drives it with simulated mouse and keyboard input, then inspects the clipboard, the files and the app log. It runs on the real desktop, not in a test harness.

## Phases 1–2

### Build and tests

| Check | Result |
|---|---|
| `dotnet build AnjScreen.slnx` | **Pass.** 0 warnings, 0 errors. |
| `dotnet test --solution AnjScreen.slnx` | **Pass.** 58 of 58: coordinates (synthetic 100% + 150% layouts, negative origin, cross-boundary), colors, document JSON, undo, hit testing, archive (naming, collisions, one entry per capture, repeated saves, regeneration of a missing PNG, refused Save As into `.anjscreen`, unwritable folder then retry elsewhere, autosave after edits and undo), rendering (size, pixels, hidden layers, DPI independence), settings. |

### Vertical slice

| Step | How | Result |
|---|---|---|
| App starts in the tray, single instance | Automated end-to-end | **Pass.** A second start (`--capture`) signals the running copy instead of starting another. |
| PrtScn → overlay | Automated end-to-end | **Not verified.** The hotkey registers, but the simulated PrtScn did not reach it, most likely because Lightshot (running on this machine) hooks the key. The same capture was started with `AnjScreen.exe --capture`. **Needs a manual try with Lightshot closed.** |
| Shift+PrtScn | Log | **Fails on this machine:** registration error 1409 (shortcut already taken by another app, most likely Lightshot). The app shows a notification about it. |
| Drag a region → original archived | Automated end-to-end, drag (200,200)→(600,450) | **Pass.** One PNG of 400×250 and one `.anjscreen\<id>\` folder right after mouse-up. |
| Rectangle → Ctrl+C | Automated end-to-end | **Pass.** Clipboard image 400×250; `capture.json` has one rectangle. Pasting into Paint was not checked by hand. |
| Ctrl+E → editor → move the rectangle → save | Automated end-to-end | **Pass.** The editor opens with the rectangle; moving it gives bounds (110, 90) in the JSON; Ctrl+Z restores (60, 60), Ctrl+Y gives (110, 90) again; still one entry. |
| Restart → Recent captures → editor | Unit tests (reopen from archive) | **Partly verified.** Reopening a saved capture is covered by tests; the tray menu path after a restart was not driven. **Needs a manual try.** |

## Section 7 acceptance checks

| # | Check | Result | Notes |
|---|---|---|---|
| 1 | Everyday capture | **Mostly verified** | Region, text (two lines), rectangle and arrow drawn in the overlay; copy verified for rectangle (Phase 2) and at source size from the editor (Phase 3). Paste into Paint not checked by hand. |
| 2 | Persistence | **Partly verified** | Overlapping text, rectangle and arrow; rectangle hidden, text brought to the top: `capture.json` has that order, the hidden flag and the text as text. Reopening restores layers (unit tests). A real app restart followed by **Recent captures** was not driven. |
| 3 | Editor handoff | **Pass** | Drew in the overlay, Ctrl+E, then undo/redo in the editor, zoom to 600 %, copy: 500 × 300, the source size, with no handles or UI. Save As was not driven (it opens a file dialog); it uses the same flattening as copy. |
| 4 | DPI and multi-monitor | **Partly verified** | 200×100 regions on the left (negative-origin) monitor, across the boundary (x −100 → 100) and on the primary all gave exactly 200×100. **Mixed scale (100% + 150%) not verified, needs physical setup** (both monitors here are 100%). |
| 5 | Color picker | **Pass** | See "Color picker and Settings" below: #3366CC sampled, all four strings exact, B=0 gives `#336600` and `rgb(51, 102, 0)`, a cancelled pick changed nothing in the history folder. |
| 6 | Settings and failures | **Partly verified** | Folder change saved; a relative path refused (end to end) and an unwritable folder refused (unit test); a shortcut held by another app is reported (Shift+PrtScn on this machine). A full restart with changed hotkeys was not driven end to end (settings round-trip is unit-tested). Capturing into a folder that can't be written showed the "Not saved" window with the path (end to end). Choose another folder opened the folder dialog; saving there is covered by unit tests only, because filling in the dialog needs typed input (see Phase 5). |
| 7 | Cancel and identity | **Pass** | Esc before selecting wrote no files; copy, editor handoff and repeated saves kept one entry per capture (also covered by unit tests). |

## Issues found and fixed during Phase 2

- The editor's toolbar made the window too narrow to show the image; tools moved to a side strip and the initial window size accounts for it.
- A capture started by a second launch (`--capture`) could fail to get keyboard focus; the launcher now passes foreground rights to the running copy.
- An empty `.staging` folder was left behind after each capture; it is now removed.
- Completed edits were only saved on Copy, Save or Close; every completed edit (and undo or redo) now schedules a save.
- The color-picker shortcut (Ctrl+Alt+P) was registered although the picker does not exist yet; it is no longer registered until Phase 4.

## Color picker and Settings (2026-12-11)

Same machine and monitors as above. Build: 0 warnings, 0 errors. Tests: **95 of 95 pass** (adds color formats and parsing, the color editor, hotkey rules, and the Settings view model: saving every field, shortcut conflicts, duplicate shortcuts, unwritable and relative folders, Start with Windows failure, pausing shortcuts while open).

| Check | How | Result |
|---|---|---|
| Pick a known `#3366CC` patch | Automated end-to-end: a #3366CC window, `--pick-color`, click on it | **Pass.** Auto-copied `#3366CC`; HEX box `#3366CC`, R/G/B 51 102 204. |
| Copy buttons | UI Automation, each "Copy as" button | **Pass.** `#3366CC`, `rgb(51, 102, 204)`, `Color.FromArgb(51, 102, 204)`, `Color.FromRgb(51, 102, 204)`. |
| Edit B to 0 | UI Automation, Blue box = 0 | **Pass.** HEX box `#336600`; copies `#336600`, `rgb(51, 102, 0)`, `Color.FromArgb(51, 102, 0)`, `Color.FromRgb(51, 102, 0)`. |
| Invalid input | HEX `#12`, then R = 300 | **Pass.** The color stayed at the last valid value (`#336600`). |
| Cancel a pick | `--pick-color`, Esc | **Pass.** Overlay closed, no color window, 0 files in the history folder. |
| Magnifier | Screenshots of the picker and of the capture overlay | **Pass.** 11×11 grid, center marker, swatch and HEX next to the cursor; undimmed for the picker, over the dimmed screen for capture. |
| Settings opens, all five tabs load | `--settings`, select every tab | **Pass.** No errors in the log. |
| Change the history folder, Apply | UI Automation | **Pass.** `settings.json` updated and the folder created. A relative path was refused with "Use a full path" and nothing was saved. |
| Shortcut held by another app | Shortcuts tab on this machine | **Pass.** Shift+PrtScn (held by another app here, most likely Lightshot) shows "In use by another app"; it does not stop other settings from being saved. |
| Shortcuts paused while Settings is open | Log | **Pass.** "Hotkeys suspended" on open; registered again on close. |
| "More…" color dialog | Annotations tab › More… | **Pass.** The dialog opens with the current color, presets and copy buttons. |
| Theme | Light at startup; Light → Dark live with Apply | **Pass** (screenshots). |
| Start with Windows | — | **Not driven** (it writes to the real registry Run key). Unit-tested with a fake. |
| Real hotkey Ctrl+Alt+P | — | **Not verified** with a physical key press; registration succeeded per the log. |

### Issues found and fixed

- A shortcut that another app took after it was saved (Shift+PrtScn here) blocked saving every other setting. It is now a warning; only a newly entered shortcut that cannot work blocks saving.
- `--settings`, `--pick-color` or `--capture` sent in the first seconds after AnjScreen starts were lost. The signal events are now created first thing at startup, so an early request waits until the app is ready.
- Forcing the Fluent theme at startup by loading a fresh copy of `Fluent.xaml` drew controls washed out in the dark theme. The original copy from `App.xaml` is now kept and reused for "Use the Windows setting".

## Phase 3: text, layers, zoom, open image (2026-12-11)

Same machine as above. Build: 0 warnings, 0 errors. Tests: **129 of 129 pass** (adds text layout, in-place typing and its undo steps, restyling while typing, the toolbar's text and layer-order commands, the layers panel, zoom steps, and importing plain images).

End to end in the real app (simulated mouse and keyboard, UI Automation), on a 500 × 300 capture:

| Check | Result |
|---|---|
| Text tool in the overlay: click, type two lines | **Pass.** The text box held `Hello AnjScreen` + new line + `second line`. Screenshots while typing and after finishing show the text in exactly the same place. |
| Ctrl+C while typing with nothing selected | **Pass.** The overlay stayed open and the clipboard was unchanged (the image was not copied). |
| Ctrl+A, Ctrl+C while typing | **Pass.** The clipboard got the typed text. |
| Esc while typing | **Pass.** Typing finished, the overlay stayed open, and `capture.json` has one text layer. |
| Rectangle and arrow, then Ctrl+E | **Pass.** The editor opened with layers `Arrow`, `Rectangle`, `“Hello AnjScreen second…”` (topmost first). |
| Layers panel: select the bottom row, Bring forward twice | **Pass.** Text on top; `capture.json` order is rectangle, arrow, text. |
| Eye toggle on the rectangle; Ctrl+Z; Ctrl+Y | **Pass.** Saved as hidden, then visible, then hidden again; the image hides it and the row is greyed. |
| Double-click the text in the editor and add to it | **Pass.** Saved as `second line (edited)`. |
| Zoom | **Pass.** Opens at 100 %; six steps in reach 600 %; Ctrl+0 gives 100 %; Fit gives 108 % for this window. |
| Copy at 600 % | **Pass.** The clipboard image is 500 × 300. |
| Ctrl+O with a 320 × 180 JPG from outside the history folder | **Pass.** A second editor opened; the history folder now has two entries, the new one 320 × 180; the picked file is unchanged (also a unit test). |
| Middle-button and Space+drag panning, Ctrl+wheel | **Not driven** (simulated wheel and middle button were not set up); the code paths are small, but a manual try is worth it. |

### Issues found and fixed

- The editor opened at 99 % instead of 100 %: fitting reserved room for scroll bars that a fitted image never shows.
- A light focus rectangle surrounded the whole layers list after clicking a row; removed.

### Deviations from the task

- Layers are reordered with the Up/Down buttons and Ctrl+] / Ctrl+[; drag and drop in the layers panel is not implemented.
- Esc while typing **keeps** the text (it finishes the edit) rather than discarding it; Ctrl+Z right after undoes the whole text.

## Phase 5: quick copy, save failures, PrtScn link (2026-12-11)

### Build and tests

| Check | Result |
|---|---|
| `dotnet build AnjScreen.slnx` | **Pass.** 0 warnings, 0 errors. |
| `dotnet test --solution AnjScreen.slnx` | **Pass.** 140 of 140. New: Ctrl-drag copies, closes and still archives; a normal drag stays open; a busy clipboard keeps the overlay open with the error; quick copy still copies when the history folder can't be written; a Ctrl-click without a region writes nothing; "Not saved" window: Choose another folder saves there (and moves history to it when history was the broken folder, but not when the capture lived elsewhere), a folder that fails too keeps the window open, cancelling the picker changes nothing, Retry succeeds once the problem is gone; the Settings button opens `ms-settings:easeofaccess-keyboard`. |

### Automated end to end

| Check | Result |
|---|---|
| Ctrl held while dragging 300 × 200 | **Pass** (twice). The overlay closed on release, the clipboard held a 300×200 image, and there was exactly one history entry. The log shows "Quick copy on release". |
| History folder is a file, so it can't be created | **Pass.** A "Not saved" window appeared in the corner with the capture id, the error and the path, plus Retry, Choose another folder… and Close. In one run the keyboard stayed in the overlay; in others another app had the keyboard throughout, so that check was not conclusive. |
| Choose another folder… | **Partly.** The folder dialog opened, titled "Choose the capture folder" and owned by AnjScreen. Picking a folder in it was **not** driven: its path box offers no automation value, and typing into it is not safe while someone else is using the PC (see the note below). Saving to the picked folder is covered by unit tests. |
| Settings › Shortcuts | **Pass.** The PrtScn hint and the **Open Windows keyboard settings** button are shown (screenshot). The button itself was not clicked end to end, so as not to open Windows Settings during the run; the link it opens is unit-tested. |

### Not verified

- Choosing a folder in the real folder dialog and seeing the capture saved there (unit tests only).
- Retry in the real window after fixing the folder (unit tests only).
- Mixed display scaling (needs a 100 % + 150 % setup).

### Test-run note

While these checks ran, the PC was in use: Visual Studio's Properties window had the keyboard. In the first run my script mistook an Outlook reminder window for the folder dialog and then typed a folder path followed by Enter, which went to whichever window had the keyboard, most likely that Properties window. Later runs only looked for AnjScreen's own windows and sent no keystrokes.

## Light and dark theme everywhere (2026-12-14)

Reported: with the Light theme, the tray menu, the capture overlay's panels and the editor's toolbars and layers panel stayed dark.

Fixed: AnjScreen's own panel colors are now in `Theme.Light.xaml` and `Theme.Dark.xaml`, switched together with the Fluent theme (System follows the Windows app mode and changes with it). The tray menu is recreated after a theme change. Layer icons have a faint outline so white or black drawings stay visible on either theme.

| Check | Result |
|---|---|
| Build (Release; Debug was locked by a running AnjScreen) | **Pass.** 0 warnings, 0 errors. |
| Tests | **Pass.** 148 of 148. New: light/dark for each setting, both palettes have the same keys, text contrasts with its panel in both. |
| Look in both themes | **Pass, rendered off-screen.** The real editor, capture overlay (selection and toolbars) and tray menu were drawn to images in Light and Dark and looked at. A second AnjScreen could not be started on screen because one was already running. |
| Switching while running | **Not checked on screen.** Covered by how it works: the swapped dictionaries are used through DynamicResource, and the tray menu is rebuilt on the Changed event. |

## Phase 6: pixelate/blur, numbered steps, crop, history window (2026-12-14)

Built: the Pixelate/blur tool (B), numbered step badges (N), crop and remove crop in the editor (C), and the History window (tray menu › History…). Redactions are computed from `original.png` when drawn, copied and saved; a crop is stored as an offset and size in `capture.json`, so `original.png` stays whole.

| Check | Result |
|---|---|
| Build (Release; Debug was locked by a running AnjScreen) | **Pass.** 0 warnings, 0 errors. |
| Tests | **Pass.** 173 of 173. New (25): pixelate averages blocks, blur keeps flat areas and softens edges, a redaction hides only its own area at source size and a hidden one reveals the original, redaction/step/crop survive save and reload, strength presets, pixelate↔blur switch with undo, hit testing for both; step numbering, badge centring and resizing around its centre with undo, badge drawing; crop keeps layers on the picture and undoes, a second crop is relative to the first, Remove crop in the editor, crop offered only in the editor, a cropped capture reopens cropped with `original.png` whole; history lists newest first with thumbnails, opens in the editor, asks before deleting and removes both files, refuses a capture open in an editor, shows new captures. |
| Look in both themes | **Pass, rendered off-screen.** The real editor (pixelate and blur areas, three step badges, layers panel), the cropped editor, the overlay with the Step and Pixelate tools active, and the History window were drawn to images in Light and Dark and looked at. The flattened exports matched the editor. |
| Recycle Bin | **Not checked on the real Recycle Bin.** Tests replace it with a plain delete so they do not fill yours; the app uses `SHFileOperation` with "allow undo". |
| Drawing by hand (drag a crop, place steps, drag a pixelate area) | **Not checked on screen.** Your AnjScreen was running and I did not inject mouse or keyboard input while you were working. The canvas gestures share the code paths covered above. |

## Tray menu on left click, previews in Recent captures (2026-12-14)

| Check | Result |
|---|---|
| Build (Release) | **Pass.** 0 warnings, 0 errors. |
| Tests | **Pass.** 178 of 178. New (5): the tray icon opens its menu on left or right click and keeps the double-click delay; thumbnails are scaled down with the full size text, small images are not enlarged, the cache is reused until the file changes, missing or broken files give no thumbnail. |
| Recent captures look | **Pass, rendered off-screen** in Light and Dark: a 128 × 72 preview, then the time and size, for wide, tall and normal captures. |
| Left click on the real tray icon | **Not checked on screen** (your AnjScreen was running). The setting is checked by a test, and the library's code was read: a left click opens the menu after the double-click time; a double-click cancels it and starts a capture. |

## Color picker: alpha, HSV/HSL, recent colors, favorites, shades, named colors (2026-12-14)

| Check | Result |
|---|---|
| Build (Release) | **Pass.** 0 warnings, 0 errors. |
| Tests | **Pass.** 244 of 244. The old editor tests were rewritten for the new fields, and the total grew by 66. They cover: every copy format for opaque and half-transparent #3366CC; HEX with alpha (parse, print, JSON); HSV/HSL conversion of the sample and a round trip of 5,832 colors; shades rows (ends included, alpha); the 140 named colors match WPF's `Colors` exactly, and nearest-name lookup; the editor (fields stay in step, typing is not overwritten, invalid input keeps the last color, alpha, opaque dialog, hue kept through greys and black, HSV/HSL typing); recent colors (newest first, no duplicates, limit, trimmed when Settings lowers it, 0 = off); favorites; everything kept in `colors.json` after a restart and a broken file starting empty; the color window (copy buttons follow Settings, copying adds to recent colors, clicking a shade copies in the Settings format, shade count and target, the star, the named-color filter keeps alpha); Settings saves the new options, needs at least one copy button, corrects out-of-range values and gives an older settings file the new defaults. |
| Color window look | **Pass, rendered off-screen** in Light and Dark: the Copy tab, the Shades tab with alpha 160 (checkerboard shows through), the Named colors tab filtered to "blue", and the color dialog (no alpha bar or A field). Recent and favorite chips show, including a translucent one. Two fixes after the first render: the A field was cut off (window widened to 624), and the "WinForms name" label in Settings was cramped. |
| Settings › Color picker look | **Pass, rendered off-screen** in Light and Dark: copy-format checkboxes with examples and notes, the two sliders and their hints. |
| By hand on screen | **Not checked** (your AnjScreen was running, and no input was simulated): dragging in the color area and bars, right-click menus on chips, choosing the shades target in the nested dialog, and a real Ctrl+Alt+P pick. The view models behind them are covered by tests. |

## Test-harness note


In one automated sequence (an Esc-cancelled capture followed by a cross-monitor drag), simulated `SetCursorPos` calls left the real cursor at x = −1920 (checked with `GetCursorPos`), so the capture was 1820×100. The app captured exactly where the cursor actually was, and the same drag on its own gave 200×100. This is an artifact of the simulated input, not of the app, but a manual cross-monitor drag is worth one try.

## Small-image editor toolbar (2026-12-14)

Open a 32 × 24 image, resize the editor to its minimum height, and switch between Select, Text, and Pixelate/blur. Check that every visible toolbar button fits above the bottom edge and responds to pointer hit testing. Repeat in a taller window.

Passed with the built WPF editor in an off-screen window at 520 and 800 DIPs high. All 22 Select buttons and all 23 buttons in each of the Text and Pixelate/blur states passed the bounds and hit tests. The screenshot at minimum height showed the text-background button fully visible without a toolbar scrollbar.

## Editor panel toggle (2026-12-14)

In the built WPF editor with a 32 × 24 image, toggled the status-bar button through UI Automation. All three panels collapsed. The window shrank from 560 × 520 to 330 × 140 DIPs with the image at 100% and no workspace scrolling. The compact screenshot showed the toggle and all zoom controls. Toggling again restored the original dimensions and panels. Repeated both actions while maximized and checked the window stayed maximized. Monitor-edge sizing was tested with synthetic work areas, including a negative X origin.

## Light and dark UI refresh (2026-12-14)

Rendered the Release WPF settings, history, editor, color window, save-error dialog, tray menu, capture overlay, and color-picker overlay in both themes with temporary data and a synthetic screen. Checked every Settings tab, the history layout at its minimum width, the editor panel toggle, and named-color copying. At a color-window height of 460 DIPs the footer remained visible. Both palette text/selection contrast checks and the full suite passed (249 tests).

The overlay review used a simulated display. Physical mixed-DPI hardware and screen-reader use remain unverified.

## Color window tabs and shades (2026-12-14)

Rendered the Release window in Light and Dark. Checked square previews, active tab headers, the content boundary, and themed named-color labels. The named grid exposed 140 colors in three columns with HEX tooltips. Switching to hue order and filtering for "corn" put Cornsilk before CornflowerBlue. With 32 shades in each row, invoking a shade through UI Automation updated Edited without writing to the test clipboard. All 251 tests passed.

## Settings tabs and popup palettes (2026-12-14)

Rendered Settings at minimum width in Light and Dark and selected all five tabs. Each showed its selected header and content. Opened the built tray menu, its Recent captures submenu, and a populated History tile's context menu with sample data. Checked menu surface, border, text and submenu highlight colors against the active palette. All 252 tests passed.

## Open capture from the tray (2026-12-14)

With no editor or Settings window open, clicked **Open capture…** in the Debug tray menu. Before the fix the native picker used the popup as its owner and disappeared when it closed. With the fix the picker stayed open through menu dismissal. Cancelled and reopened it twice in the same process, then selected a temporary capture.json and verified that its editor opened. All 252 tests passed.

## Pick again window visibility (2026-12-15)

Placed the result window over a solid blue test window and invoked Pick again. The previous build captured a gray title-bar pixel. In the updated Release build, sampled positions under the title, content, footer and shadow all matched the blue background in both themes. Escape restored the previous edit, and a second pick returned the sampled blue. All 255 tests passed.
