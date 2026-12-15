# AnjScreen

A small Windows tray app for screenshots: press a key, drag a region, draw on it, copy or save. Every capture is kept in a history folder and stays editable later.

> **Status: Phases 1–6.** Capture (including Ctrl-drag quick copy), annotate (including text, numbered steps, pixelate/blur and layers), copy, save, the history archive with recovery when a folder can't be written, the separate editor with zoom and crop, the history window, the screen color picker and Settings work. Not yet checked: monitors with different scale factors (needs that hardware). See [docs/agent-task.md](docs/agent-task.md) for the full task.

## Build and run

Requirements: Windows 10/11, .NET 10 SDK (Visual Studio 2026 with the .NET desktop workload is optional).

```powershell
dotnet build AnjScreen.slnx
```

```powershell
dotnet test --solution AnjScreen.slnx
```

```powershell
dotnet run --project AnjScreen
```

The app starts in the notification area (tray). Starting it a second time does not open a second copy; instead these switches ask the running copy to do something, which is handy for desktop shortcuts:

| Switch | Does |
|---|---|
| `AnjScreen.exe --capture` | Start a region capture |
| `AnjScreen.exe --pick-color` | Start the screen color picker |
| `AnjScreen.exe --settings` | Open Settings |

## Using it

1. Press **PrtScn** (or double-click the tray icon, or choose **Capture region** in the tray menu).

   The tray menu opens with a left or a right click on the icon. After a left click it waits the Windows double-click time (about half a second), so that a double-click can start a capture instead. **Recent captures** in that menu shows a small preview of each capture with its time and size.

2. Drag a region. The size label shows the size in real screen pixels.
3. Pick a tool on the side panel and draw. Each drawing is its own object: switch to Select (**V**) to move, resize, recolor or delete it.
4. **Ctrl+C** copies the result and closes the overlay. The capture is already saved in the history folder.

**Quick copy:** hold **Ctrl** when you start dragging. The size label says "copy on release", and releasing the mouse copies the region and closes the overlay straight away, with no drawing step. The capture is still saved to history.

**If a capture can't be saved** (the history folder was removed, a drive is gone, no permission), a small "Not saved" window appears in the corner with the error and the path. The capture stays in memory and you can still copy it. **Retry** tries the same place again; **Choose another folder…** saves it there, and if the history folder itself was the problem, new captures go to the new folder too. Closing the window keeps the capture in memory until AnjScreen exits; it tries again on your next edit or Ctrl+S.

### Text

Pick the Text tool (**T**) and click where the text should start, then type. **Enter** starts a new line; **Esc**, **Ctrl+Enter** or a click elsewhere finishes. While you type, Ctrl+C, Ctrl+V, Ctrl+X, Ctrl+Z and Ctrl+A work on the text, not on the image.

- The toolbar shows three text sizes and a **background** button (a semi-transparent plate behind the text) while the Text tool is active or a text is selected. Changing the color, size or background while typing applies to that text right away.
- Double-click a text with the Select tool (or click it with the Text tool) to edit it. Emptying a text deletes it.
- The box grows with the text. Drag its side handles to give it a fixed width, and the lines wrap.
- Text is stored as text in `capture.json`, so it stays editable after a restart.

### Numbered steps and pixelate/blur

- **Numbered steps** (**N**): each click places a filled circle with the next number (1, 2, 3…). The number is one more than the highest on the image, so deleting step 2 does not renumber the others. The text size buttons set the badge size; the number is black or white, whichever reads better on the chosen color.
- **Pixelate / blur** (**B**): drag over anything to hide it (names, e-mail addresses, passwords). The droplet button switches between pixelate and blur, for the next area or the selected one. The thickness buttons set the strength. The effect is always computed from the untouched original, so you can move, resize, hide or delete the area later, and the hidden content was never painted over in `original.png`. In the copied and saved image it really is pixelated or blurred.

### The editor window

**Ctrl+E** in the overlay (or **Recent captures** in the tray menu) opens the capture in a normal window with the same tools, plus:

- **Layers panel** (right): one row per drawing, topmost first. Click a row to select that drawing, even when it is hidden or covered by others. The eye hides or shows it; the arrows (or **Ctrl+]** / **Ctrl+[**) move it up or down. All of this can be undone.
- **Hide editor panels** (left end of the status bar) hides the annotation toolbar, command bar, and layers together. The window fits around the picture at the current zoom as space allows. Click the same button to restore the panels and previous window size. A maximized editor stays maximized. An editor opened with **Open in editor** (or **Ctrl+E**) from a capture starts with the panels hidden; one opened from History, Recent captures or a file starts with them shown.
- **Zoom** (bottom right): zoom out and in (also **Ctrl+−** / **Ctrl++** or **Ctrl+mouse wheel**), **100 %** (**Ctrl+0**) and fit to window. 100 % means one image pixel per screen pixel. Copying and saving always use the original size, whatever the zoom.
- **Pan:** scroll bars, the middle mouse button, or hold **Space** and drag.
- **Crop** (**C**, or the crop button): drag over the area to keep. Drawings stay where they are on the picture. The original is kept, so **Remove crop** (next to it) brings back the whole image at any time, even after a restart, and Ctrl+Z undoes a crop like any edit. Crop is only in the editor, not the overlay (there you just drag a new region).
- **Open image or capture…** (**Ctrl+O**): a capture from history opens with its layers. Any other PNG, JPG or BMP is copied into the history folder as a new capture (the file you picked is not changed).

### History window

**History…** in the tray menu shows every capture in the history folder as a thumbnail, newest first. New captures appear by themselves.

- **Double-click** or **Enter** opens a capture in the editor with its layers; **Ctrl+C** copies the image; right-click for **Show in folder** and **Delete**.
- **Delete** asks first and moves the PNG and its editable data to the **Recycle Bin** (nothing is deleted for good). A capture that is open in an editor is not deleted: close the editor first.
- The folder path at the top opens the history folder in Explorer; **F5** refreshes.

### Picking a color from the screen

1. Press **Ctrl+Alt+P** (or choose **Pick screen color** in the tray menu). The screen freezes and a magnifier follows the cursor.
2. Click a pixel (or press Enter). Arrow keys move the cursor by 1 px, Shift+arrows by 10 px; Esc cancels.
3. The color window opens and, by default, the color is already on the clipboard in the format chosen in Settings.
4. Edit the color, then click a button on the **Copy** tab.

Editing the color:

- **Color area and bars:** drag in the square to set saturation (left to right) and brightness (bottom to top). The bar below it sets the hue, and the checkered bar sets alpha (transparency). Arrow keys work too once one of them has focus.
- **Typed values:** HEX (`#RGB`, `#RRGGBB`, or `#AARRGGBB` with alpha first, as in XAML), R/G/B/A from 0 to 255, HSV and HSL. They all stay in step. Invalid input turns red and the last valid color is kept.
- **Name:** the nearest named color (the CSS/X11 names that WPF and WinForms share), marked "nearest" when it isn't exact.
- **Recent:** the last colors you picked, copied or chose (20 by default; set the number in Settings). Click one to use it. Right-click to copy it, add it to favorites, use it as the shades target, remove it, or clear the list.
- **Favorites:** **☆ Add** saves the edited color, **★ Remove** takes it out. Click a favorite to use it; right-click for more.
- **Shades tab:** three rows from the edited color to black, to white, and to a color you choose (click the small swatch after "To"). Each row has 8 colors by default, both ends included; set the number in Settings. Click a shade to use it as the edited color. Right-click to copy it or add it to favorites.
- **Named colors tab:** all 140 named colors in three columns. Sort by name or hue, filter by name or HEX, and hover over a color to see its HEX value. Click one to use it; the current alpha is kept.

Copy formats for #3366CC. The Copy tab shows the ones ticked in Settings.

| Button | Opaque | With alpha 128 |
|---|---|---|
| HEX | `#3366CC` | `#3366CC` (no alpha) |
| HEX ARGB | `#FF3366CC` | `#803366CC` |
| HEX RGBA | `#3366CCFF` | `#3366CC80` |
| RGB | `rgb(51, 102, 204)` | no alpha |
| RGBA | `rgba(51, 102, 204, 1)` | `rgba(51, 102, 204, 0.5)` |
| HSL | `hsl(220, 60%, 50%)` | no alpha |
| HSLA | `hsla(220, 60%, 50%, 1)` | `hsla(220, 60%, 50%, 0.5)` |
| HSV | `hsv(220, 75%, 80%)` | no alpha |
| C# WinForms | `Color.FromArgb(51, 102, 204)` | `Color.FromArgb(128, 51, 102, 204)` |
| C# WPF | `Color.FromRgb(51, 102, 204)` | `Color.FromArgb(128, 51, 102, 204)` |
| WPF name | `Colors.RoyalBlue` (nearest) | same |
| WinForms name | `Color.RoyalBlue` (nearest) | same |
| Float 0–1 | `0.2f, 0.4f, 0.8f` | `0.2f, 0.4f, 0.8f, 0.502f` |

Screen pixels are always opaque, so alpha only comes from editing. The color dialog for drawing colors (**More colors…**) has no alpha, because drawings are opaque. It still shows recent colors, favorites, shades and named colors.

Picking a color never creates a capture in the history folder. **Pick again** picks a new color into the same window.

### Settings

Open **Settings…** from the tray menu.

| Tab | What you can set |
|---|---|
| General | Start with Windows, notification after a capture is saved, theme (Windows setting, Light, Dark). The theme applies everywhere: capture overlay, editor, Settings, color windows and the tray menu. |
| Capture | History folder (Browse…, Open, Use default), magnifier while selecting, default Save As format and JPG quality |
| Shortcuts | Region capture, full-screen capture and color picker. Click a box and press the keys; Backspace clears it. A shortcut another app already holds is flagged "In use by another app". **Open Windows keyboard settings** goes to the page where Windows can give PrtScn to the Snipping Tool. |
| Annotations | Default color (presets or More… for any color), line thickness and text size for new captures |
| Color picker | Whether to copy automatically on pick, and in which format (also used when you copy a shade); which copy buttons the color window shows (at least one); how many recent colors to keep (0–100, 0 turns the list off); how many colors each shades row has (3–32) |

OK and Apply check that the folder can be written to and that new shortcuts are free before saving; nothing invalid is saved. Global shortcuts are paused while Settings is open so you can record them.

### Shortcuts

| Where | Key | Action |
|---|---|---|
| Anywhere | PrtScn | Capture a region |
| Anywhere | Shift+PrtScn | Capture the whole monitor under the cursor (copied and saved) |
| Anywhere | Ctrl+Alt+P | Pick a color from the screen |
| Overlay, while selecting | Arrows / Shift+arrows | Move the selection by 1 / 10 px |
| Overlay, while selecting | Ctrl+arrows | Resize the selection by 1 px |
| Overlay, while selecting | Ctrl+A | Select the whole monitor |
| Overlay | Ctrl+drag | Quick copy: copy the region on release and close |
| Overlay and editor | V, R, O, L, A, P, H, T, N, B | Select, Rectangle, Ellipse, Line, Arrow, Pen, Highlighter, Text, Numbered step, Pixelate/blur |
| Editor | C | Crop (drag the area to keep; Esc cancels) |
| Overlay and editor | Ctrl+] / Ctrl+[ | Bring the selected drawing forward / send it backward |
| While typing text | Enter / Ctrl+Enter or Esc | New line / finish |
| Overlay and editor | (toolbar) More colors… | Any color for the drawing, using the same color editor as the picker |
| Overlay and editor | Shift while drawing | Square / circle, or 45° angles for lines and arrows |
| Overlay and editor | Ctrl+C | Copy the image |
| Overlay and editor | Ctrl+S | Save to history now (it also saves by itself) |
| Overlay and editor | Ctrl+Shift+S | Save as PNG, JPG or BMP |
| Overlay and editor | Ctrl+Z / Ctrl+Y (or Ctrl+Shift+Z) | Undo / redo |
| Overlay and editor | Delete | Delete the selected drawing |
| Overlay | Ctrl+E | Open in the editor window (undo history comes along) |
| Overlay | Esc or Ctrl+X | Finish typing or cancel the current drag, otherwise close (drawings are kept) |
| Editor | Ctrl+O | Open a capture, or any PNG, JPG or BMP as a new capture |
| Editor | Ctrl++ / Ctrl+− / Ctrl+0 | Zoom in / out / 100 % (Ctrl+wheel zooms at the mouse) |
| Editor | Space+drag or middle-drag | Pan |
| History window | Enter / Ctrl+C / Delete / F5 | Open / copy / move to the Recycle Bin / refresh |
| Color picker | Click or Enter / Esc | Pick / cancel |
| Color picker | Arrows, Shift+arrows | Move the cursor by 1 / 10 px |

## Where files are stored

| What | Where |
|---|---|
| Captures (ordinary PNGs) | `Pictures\AnjScreen\<date>_<time>_<id>.png` |
| Editable data per capture | `Pictures\AnjScreen\.anjscreen\<id>\` (hidden): `original.png` (never changed) and `capture.json` (the drawings) |
| Settings | `%LOCALAPPDATA%\AnjScreen\settings.json` |
| Recent and favorite colors, shades target | `%LOCALAPPDATA%\AnjScreen\colors.json` |
| Log | `%LOCALAPPDATA%\AnjScreen\logs\anjscreen.log` |

To reopen a capture for editing, use **History…** or **Recent captures** in the tray menu, or **Open capture…** and pick the PNG. Picking any other image makes a new capture from it.

## Known limitations

- **PrtScn may be taken by another program.** Windows 11 can give PrtScn to the Snipping Tool (*Settings → Accessibility → Keyboard → Use the Print screen key to open screen capture*), and tools such as Lightshot hook the key too. AnjScreen shows a notification when it cannot register a shortcut, and Settings › Shortcuts marks it "In use by another app" and has a button that opens the Windows setting. Turn that off, close the other tool, or choose another shortcut.
- HDR displays: captures use GDI, so HDR content may look washed out.
- Not yet tested on monitors with different scale factors (needs that hardware).
- After the first drawing, the capture region is locked (moving it would shift the drawings).
- Layers are reordered with buttons and shortcuts; drag and drop in the layers panel is not supported.
- Crop is in the editor only. A crop keeps drawings outside the kept area in the layers list (hidden by the crop); Remove crop shows them again.
- Opening a transparent PNG keeps its transparency; saving it as JPG or BMP turns transparent areas black.

## Contributing

Issues and pull requests are welcome. [CONTRIBUTING.md](CONTRIBUTING.md) explains how to build, test and submit changes, and [AGENTS.md](AGENTS.md) maps each feature to its code.

## License

AnjScreen is released under the [MIT License](LICENSE).

It uses [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) (MIT), [H.NotifyIcon](https://github.com/HavenDV/H.NotifyIcon) (MIT) and [Microsoft.Extensions.Hosting](https://github.com/dotnet/runtime) (MIT), restored from NuGet at build time.
