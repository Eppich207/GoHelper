# GoHelper Overlay (native)

A small native Windows app that does the same job as the [Electron version](../desktop):
it puts a GoHelper launcher icon on top of another program's window, keeps it in the spot
you choose, and opens GoHelper from it.

It's about **0.6 MB** instead of 147 MB, and nearly nothing runs while you're not using it:

- The icon, tray, shortcut and settings are native Windows UI.
- Window tracking is event-driven. Windows reports when the front window changes, moves or
  is minimised, so nothing polls.
- GoHelper itself, the unchanged extension in [`../part1`](../part1), is shown in
  **WebView2**, the Edge engine built into Windows 10/11. It only runs while the GoHelper
  window is open.

It needs only what Windows already includes: .NET Framework 4.8 and the
Microsoft Edge WebView2 Runtime (listed under Settings → Apps). Nothing gets installed,
and it never asks for admin rights.

It reads only where the followed window is, its title, and its `.exe` name. It never
injects into, changes or reads the contents of that program.

## Using it

1. Unzip `GoHelperOverlay-<version>-win.zip` anywhere you can write to, for example
   `%LOCALAPPDATA%\GoHelper Overlay Native`, and run `GoHelperOverlay.exe`.
2. **Which window to follow.** In **Overlay settings**, click **Detect…**, then click the
   app within 3 seconds. Trim the title to the part that never changes, then click **Save**.
3. **Calibrate.** Click **Calibrate…**, click the app, and drag the red-bordered icon into
   place. The spot is saved relative to the nearest window corner, in display-independent
   units, so it stays right after resizing and on scaled monitors.
4. Click the icon, or press `Ctrl+Alt+G`, to open GoHelper. It closes when you click
   elsewhere or press Esc.

The tray menu has **Open GoHelper**, **GoHelper settings (buttons)…**,
**Calibrate icon position**, **Overlay settings…**, **Open log folder** and **Quit**.

**Speed vs. memory.** By default nothing runs between opens, so each open starts the Edge
engine again, which takes a moment. **Keep GoHelper loaded** in Overlay settings keeps it
running in the background instead: it opens instantly but uses about 100 MB more memory.
`timing.log` shows how long each open took and which step took the time.

### Where things are stored

| What | Where |
| --- | --- |
| Overlay settings | `%APPDATA%\GoHelper Overlay Native\config.json` |
| GoHelper buttons and settings | `%APPDATA%\GoHelper Overlay Native\storage.json` |
| Error log (if something goes wrong) | `%APPDATA%\GoHelper Overlay Native\error.log` |
| How long each open took | `%APPDATA%\GoHelper Overlay Native\timing.log` |
| WebView2 cache | `%LOCALAPPDATA%\GoHelper Overlay Native\WebView2` |

Buttons from Edge or the Electron version don't carry over automatically. Use the
export/import in GoHelper's settings page.

## Building

It builds on Windows, Linux or macOS with the .NET SDK (8 or later). The output targets
.NET Framework 4.8.

```bash
dotnet build -c Release     # -> dist/GoHelperOverlay-<version>-win.zip
```

```bash
cd tests && dotnet run      # unit tests for src/Core.cs (any OS)
```

| File | Role |
| --- | --- |
| `src/OverlayApp.cs` | Ties it together: tracking → icon, popup, tray, shortcut |
| `src/Tracker.cs` | Event-driven tracking (`SetWinEventHook`) plus a 1-second safety check |
| `src/IconWindow.cs` | Layered, always-on-top, never-focused icon; calibration drag |
| `src/WebHost.cs` | WebView2 popup and settings windows; storage bridge |
| `src/shim.js` | Gives `part1/` the `chrome.storage` / `chrome.runtime` APIs it uses |
| `src/Core.cs` | Geometry, matching, hotkey parsing (unit-tested) |
| `src/SettingsForm.cs` | Overlay settings |
| `src/Native.cs` | Win32 declarations (read-only for other programs) |

GoHelper's pages are served from `part1/` at `https://gohelper.example/`. That's a name
WebView2 maps to the local folder; it's never looked up on the network.
