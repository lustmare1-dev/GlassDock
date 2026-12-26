<p align="right">
  <b>English</b> | <a href="README.ru.md">Русский</a>
</p>

# GlassDock

A lightweight, minimalist auto-hiding dock and custom Start Menu for Windows 10 built with **C# (.NET 8)** and **WebView2** (HTML/CSS/JS).

Replaces the default taskbar cleanly while keeping `Alt+Tab`, `Win+Shift+S`, and fullscreen games working as expected.

> **Screenshots:** drop your screenshots into an `assets/` folder and link them here (`![Dock](assets/dock.png)`).

## Features

- **Smooth auto-hiding dock** — slides up when the cursor reaches the bottom edge and hides automatically without blocking clicks.
- **Full-screen friendly** — maximized windows expand to 100% of the screen height (no empty bar left behind), and the dock stays hidden in Direct3D fullscreen games.
- **Pinned & running apps** — automatic app icons, active window indicators, click to focus/minimize, right-click to pin, unpin, open a new window, or close.
- **Custom System Tray** — reads background tray icons directly from Windows and displays them in a matching popup grid (left-click, double-click, and right-click menus supported).
- **Custom Start Menu (`Win` key)** — opens alongside the dock with a collapsible sidebar (User, Documents, Pictures, Settings, Power), recently added apps, alphabetical folders, and instant search. System shortcuts like `Win+Shift+S`, `Win+D`, and `Win+E` remain untouched.
- **Built-in Volume & Clock** — scroll wheel over the speaker icon to adjust volume, click for a slider, right-click to mute.
- **3 Themes & 2 Languages** — **Glass**, **Dark**, and **Light** themes; **English** (default) and **Russian** UI.
- **Low memory footprint** — uses the built-in Windows WebView2 engine instead of bundling Chromium.

## Requirements

- Windows 10 (64-bit)
- [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/en-us/microsoft-edge/webview2/) (usually pre-installed)
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) (to run a Release build) or **.NET 8 SDK** (to build from source)

## Build & Run

```powershell
git clone https://github.com/lustmare1-dev/GlassDock.git
cd GlassDock
dotnet run
```

To build a standalone Release folder:

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -o .\Release
```

## Shortcuts & Emergency Hotkeys

| Shortcut | Action |
|---|---|
| `Win` | Open / close the custom Start Menu together with the dock |
| `Ctrl + Shift + Alt + D` | Force show / hide the dock |
| `Ctrl + Shift + Alt + T` | Restore the default Windows taskbar |
| `Ctrl + Shift + Alt + Q` | Exit the dock and restore the Windows taskbar |

## Configuration

Pinned apps are stored in `%LOCALAPPDATA%\CustomDock\pinned.json`.
Theme and language preferences are saved automatically in WebView2 local storage.

## License

MIT