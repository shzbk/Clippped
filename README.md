# Clippped

A minimal, passive Windows tray utility that auto-saves any image placed on
the clipboard (Win+Shift+S, PrintScreen, copy-image-from-browser, …) to a
folder of your choice.

It never modifies the clipboard, never reads non-image data, and never
touches the network.

---

## Install

### End users

1. Download the latest **`ClipppedSetup-x.y.z.exe`** from the releases page
   (~2 MB).
2. Run it. The installer is unsigned for now, so SmartScreen may show a
   "Windows protected your PC" dialog — click **More info → Run anyway**.
3. If your machine doesn't already have the **Microsoft .NET 8 Desktop
   Runtime**, the installer will download it from Microsoft (~57 MB) and
   install it for you. On machines that already have it, no download
   happens — install completes in a couple of seconds.
4. The installer offers checkboxes for desktop shortcut, Start menu entry,
   and "auto-launch on Windows startup."
5. Clippped runs silently in the system tray. Right-click the tray icon for
   the menu.

### Developers (run from source)

Requires the .NET 8 SDK on Windows.

```powershell
dotnet build .\Clippped.sln -c Release
.\Clippped\bin\Release\net8.0-windows\win-x64\Clippped.exe
```

---

## Usage

The app has **no main window** — that's by design. Everything lives in the
tray icon menu:

| Menu item            | What it does                                                                   |
|----------------------|--------------------------------------------------------------------------------|
| Pause / Resume       | Toggles the clipboard listener                                                 |
| Open save folder     | Opens your configured folder in Explorer (also: double-click the tray icon)    |
| Open last image      | Opens the most recent save in your default image viewer                        |
| Settings…            | Opens the settings dialog                                                      |
| Exit                 | Quits the app                                                                  |

### What you can configure

- **Save folder** (default: `%USERPROFILE%\Pictures\ClipboardScreenshots`)
- **Group into per-day subfolders** (`yyyy-MM-dd\`)
- **Run on Windows startup** (per-user; no admin)
- **Save notifications** (tray balloon when an image is saved)
- **Sound on save** (Windows asterisk sound)
- **Output format**: PNG (lossless) or JPG (with quality slider, 10–100)
- **File-name template** with tokens:
  - `{datetime}` → `2026-05-05_14-32-08`
  - `{date}`     → `2026-05-05`
  - `{time}`     → `14-32-08`
  - `{timestamp}` → unix epoch seconds
  - `{n}`        → 4-digit per-day counter (`0001`, `0002`, …)

The default template is `{datetime}` and the default format is PNG, so out
of the box you get `2026-05-05_14-32-08.png` files.

---

## Privacy

- Non-image clipboard contents (text, files, HTML, RTF, audio…) are **never
  read, decoded, or stored**. The format check rejects them before any data
  is touched.
- **No telemetry. No network calls of any kind.**
- The only files written are the images you copy, plus a single
  `settings.json` at `%APPDATA%\Clippped\`.

---

## Build & ship installer

Requires the .NET 8 SDK and Inno Setup 6.

```powershell
# One-time: install Inno Setup
winget install JRSoftware.InnoSetup

# Build the installer (publishes self-contained EXE, then compiles .iss)
powershell -File .\installer\build-installer.ps1
```

Output lands in `installer\Output\ClipppedSetup-1.0.0.exe` (~2 MB). That
single file is what you distribute. The installer is *framework-dependent*
— if the user's machine doesn't already have the Microsoft .NET 8 Desktop
Runtime, the installer downloads it from Microsoft on the fly.

Why framework-dependent: a self-contained build for this app weighed 68 MB,
because it bundled the entire .NET runtime. Framework-dependent ships a
208 KB EXE and lets Microsoft host the (much larger) runtime payload.

---

## Architecture

| File                          | Responsibility                                                                            |
|-------------------------------|-------------------------------------------------------------------------------------------|
| `Program.cs`                  | Entry point, single-instance mutex, exception handling, `Application.Run`.                |
| `TrayApplicationContext.cs`   | Tray icon, menu, lifecycle, UI marshalling.                                               |
| `ClipboardMonitor.cs`         | Message-only `NativeWindow` listening for `WM_CLIPBOARDUPDATE`.                            |
| `ClipboardImageHandler.cs`    | Reads image, dedup, file-name templating, PNG/JPG encode, save off-thread.                |
| `Win32ClipboardReader.cs`     | P/Invoke for raw `HGLOBAL` reads (works around the .NET 8 `GetData("PNG")` zero-buffer bug). |
| `SettingsForm.cs`             | Tabbed WinForms settings UI.                                                              |
| `AppSettings.cs`              | JSON-backed settings load/save.                                                           |
| `StartupManager.cs`           | HKCU `Run` registry helper for auto-start.                                                |
| `app.manifest`                | DPI awareness, supported OS, asInvoker execution level, UTF-8 ANSI.                       |
| `app.ico`                     | Multi-resolution app icon (16/20/24/32/48/64/128/256), generated by `tools\generate-icon.ps1`. |
| `installer\Clippped.iss`      | Inno Setup script.                                                                        |

### Clipboard read path

`ClipboardImageHandler.TryExtractImage` checks formats in this order:

1. **`PNG`** — Snipping Tool / Win+Shift+S provides this directly. Read via
   `Win32ClipboardReader` (raw `HGLOBAL`), since .NET 8's
   `Clipboard.GetData("PNG")` returns a zero-filled buffer for non-standard
   formats. PNG signature is validated before saving.
2. **CF_DIB / CF_BITMAP** — round-tripped through `System.Drawing.Image`
   and re-encoded to the configured output format.

Anything else returns `null` and the change is dropped without further
inspection. Reads retry up to 4 times with linear backoff because
`OpenClipboard` is exclusive across processes.

### Threading

- The `WM_CLIPBOARDUPDATE` message arrives on the UI thread (the
  message-only window's `WndProc`).
- The synchronous clipboard read happens on that same UI thread (STA
  required); encoding and file I/O dispatch to a thread-pool task so the
  message pump stays responsive.
- Notifications and other UI-bound callbacks are marshalled back via the
  captured `SynchronizationContext`.

### Industry-standard hygiene

- **Single-instance** named-mutex guard.
- **`asInvoker` manifest** — no UAC prompts, runs as the current user.
- **PerMonitorV2 DPI awareness** declared in the manifest.
- **UTF-8 ANSI codepage** enabled in the manifest (clean filenames).
- **Per-user HKCU autostart** — no admin required.
- **Unhandled exception handlers** surface crashes in a dialog instead of
  dying silently.
- **Self-contained single-file deployment** — end users don't install .NET.
- **Inno Setup installer** with Start menu/desktop shortcut tasks,
  uninstaller registration, and a kill-running-app step on uninstall.

## License

MIT — see [LICENSE](LICENSE).
