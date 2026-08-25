# FullScreenShots

**Press <kbd>PrintScreen</kbd> → get a full-screen screenshot saved automatically. That's it.**

A tiny (~12 KB), zero-dependency Windows app that remaps the PrintScreen key:
instead of opening Snipping Tool, every press silently saves a **lossless PNG of
your entire screen** (all monitors) to your Pictures folder — with instant
visual confirmation so you know it worked.

```
Pictures
└── Screenshots
    ├── 2026-08-25_19-59-09.png
    ├── 2026-08-25_19-59-57.png
    └── ...
```

---

## Why

On Windows 11, pressing PrintScreen opens Snipping Tool and makes you click
around before anything is saved. If all you want is *"capture my screen NOW,
file waiting for me in my Pictures folder"* — this does exactly that.

## Features

| | |
|---|---|
| 🖥️ **Full virtual screen** | Captures *all* monitors at native resolution |
| 🎞️ **Lossless PNG** | Pixel-perfect, timestamped filename |
| ⚡ **Fast** | ~100 ms press-to-saved; first press of the day too (self pre-warms) |
| 🔔 **Instant feedback** | Brief white flash + shutter sound + thumbnail toast |
| 🔁 **Self-healing** | A keep-alive task revives it within 60 s if anything kills it |
| 🚀 **Auto-start** | Launches at login via Startup shortcut |
| 🧩 **Zero dependencies** | Uses only what's already inside Windows (.NET Framework 4.x) |
| 🔒 **Offline & private** | No network access, nothing leaves your machine |
| 👤 **No admin needed** | Installs per-user |

> `Win + Shift + S` keeps working normally if you ever need a selective snip,
> and `Win + PrtScn` is untouched.

## Install (30 seconds)

1. **Download** this repo (`Code ▾ → Download ZIP`) and extract it, or `git clone` it.
2. Double-click **`installer\install.bat`**
   *(silent variant for scripted setups: `install.bat /Y`)*
3. When asked *"Also disable Snipping Tool on PrtScn?"* choose:
   - **Y** — PrintScreen belongs entirely to FullScreenShots (recommended)
   - **N** — both behaviors stay available

That's it. Press <kbd>PrintScreen</kbd> and look at `Pictures\Screenshots`.

<details>
<summary>What the installer actually does (nothing hidden)</summary>

1. Compiles `src\FullScreenShots.cs` with the .NET compiler that ships inside
   Windows itself — into `%LOCALAPPDATA%\FullScreenShots\`
2. Starts the app immediately
3. Creates a shortcut in your Startup folder (launch at login)
4. Registers a Scheduled Task `PrtScn_KeepAlive` that restarts the exe if it's
   ever found dead (checked every minute)
5. Optionally sets `HKCU\Control Panel\Keyboard\PrintScreenKeyForSnippingEnabled = 0`
   so Windows doesn't route PrtScn to Snipping Tool

No registry cleaners, no background services, no telemetry, no admin rights.
</details>

## Uninstall

Double-click **`installer\uninstall.bat`** — removes the app, task, shortcut
and registry flag in one pass. **Your screenshots are never touched.**

## Building from source

Nothing to set up — any Windows 10/11 machine can compile it:

```bat
%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe ^
    /target:winexe /platform:AnyCPU ^
    /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
    src\FullScreenShots.cs
```

(or just run `installer\install.bat`, which does this for you).

### How it works, briefly

- A low-level keyboard hook (`WH_KEYBOARD_LL`) plus a `RegisterHotKey`
  registration both watch for <kbd>VK_SNAPSHOT</kbd> — two independent
  detection paths, debounced to fire once per press
- `GDI+ BitBlt` grabs the virtual screen into a reusable bitmap; the bitmap is
  encoded straight to disk as PNG outside the input path, so slow disks never
  delay the hook
- Feedback (flash/sound/toast) runs on its own UI thread and never blocks capture
- A mutex guarantees single-instance

## Troubleshooting

| Symptom | Fix |
|---|---|
| Pressing PrtScn does nothing | Wait ≤60 s (keep-alive revives it) or rerun `install.bat` |
| Still opens Snipping Tool | Rerun `install.bat` and answer **Y**, then sign out/in once |
| Shots not appearing | Check `%LOCALAPPDATA%\FullScreenShots\log.txt` — every event is logged to the millisecond |
| Wrong monitor layout captured | By design it stitches all monitors side-by-side; edit `Capture()` in source for primary-only |

## Compatibility

Windows 10 & 11 (x64/x86). Multi-monitor supported. High-DPI / display-scaling
supported (the app is DPI-aware — you get true pixels, not scaled ones).

## License

[MIT](LICENSE) — do whatever you like, attribution appreciated.
