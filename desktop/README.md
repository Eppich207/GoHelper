# GoHelper Overlay (desktop)

A small standalone Windows app that runs GoHelper outside the browser.
It puts a GoHelper launcher icon on top of another program's window, in a spot
you choose, and keeps it there when that window moves or resizes.

It reads only where the other window is, what it is called, and which `.exe`
owns it. It never injects into, modifies or reads the contents of that program.

The GoHelper UI is the unchanged browser extension in [`../part1`](../part1),
loaded with Electron's built-in extension support.

## Using it

1. Unzip `GoHelper Overlay-<version>-win.zip` anywhere you can write to, for example
   `%LOCALAPPDATA%\GoHelper Overlay`, and run `GoHelper Overlay.exe`.
   Nothing gets installed.
2. The first time, the **Overlay settings** window opens:
   - **Which window to follow.** Click **Detect…**, then click the app you want to
     follow within 3 seconds. The title and program name are filled in for you.
     Trim the title to the part that never changes, for example drop a customer
     name, then click **Save**.
   - **Shortcut.** The default is `Control+Alt+G`, which opens GoHelper next to the icon.
3. **Calibrate the icon.** Click **Calibrate…** (or use the tray menu), then click
   the app. The icon shows a red dashed border. Drag it into your white space and
   let go. The spot is saved relative to the nearest corner of the window, so it
   stays in place when the window is resized.
4. Click the icon to open GoHelper. It closes when you click elsewhere or press
   Esc, just like the browser popup.

The icon only shows while the followed app (or GoHelper itself) is in front.
The tray icon has **Open GoHelper**, **Calibrate**, **Overlay settings** and **Quit**.

Settings are saved in `%APPDATA%\GoHelper Overlay\config.json`. GoHelper's own
buttons and categories are stored separately from Edge. To bring them over, use
the export/import in GoHelper's settings page.

## Developing

```bash
npm install
npm test          # geometry/matching unit tests
npm start         # run it (window tracking only works on Windows)
npm run dist:win  # build dist/GoHelper Overlay-<version>-win.zip (works on Linux too)
```

On Linux or macOS you can test the overlay with a fake target window:

```bash
GOHELPER_MOCK_TARGET=200,150,1000,700 npm start
```

### Test target

`test-target/` is a dummy app window, with a toolbar and a text box, to point the
overlay at before using it with a real program. Its window title is
`GoHelper Test Target` and its program is `GoHelper Test Target.exe`. The status
bar shows the window's position, size and display scale.

```bash
npx electron test-target                                    # run it
npx electron-builder --projectDir test-target --win zip --x64  # Windows zip
```

### How it works

| File | Role |
| --- | --- |
| `src/main.js` | Polls the front window 4×/s, positions the icon, opens the popup, tray, shortcut |
| `src/win32.js` | Read-only Win32 calls via [koffi](https://koffi.dev) (prebuilt, no compiler) |
| `src/geometry.js` | Corner offsets, popup placement, window matching (unit-tested) |
| `src/icon.html` | The launcher icon and calibration dragging |
| `src/settings.html` | Overlay settings |

Window bounds come from the DWM's visible frame, not the invisible resize border,
and are converted from physical pixels to Electron's DIP, so the icon lines up on
scaled (125% or 150%) displays.

### Notes

- The zip is not code-signed. If your PC only allows signed programs, ask IT.
- koffi 3 keeps its native code in per-platform packages. `dist:win` installs
  the Windows one (`--os=win32 --cpu=x64`) before building, so cross-builds work.
