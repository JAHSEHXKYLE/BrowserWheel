<div align="center">

# BrowserWheel

**Lightweight Radial Default Browser Switcher for Windows**

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D6?style=flat-square&logo=windows)](https://github.com/JAHSEHXKYLE/BrowserWheel)
[![Framework](https://img.shields.io/badge/.NET%20Framework-4.8%20(Built--in)-512BD4?style=flat-square)](https://github.com/JAHSEHXKYLE/BrowserWheel)
[![License](https://img.shields.io/badge/License-MIT-22C55E?style=flat-square)](./LICENSE)
[![Size](https://img.shields.io/badge/Binary-~110%20KB%20Single%20EXE-38BDF8?style=flat-square)](https://github.com/JAHSEHXKYLE/BrowserWheel/releases)

[简体中文](./README.md) · **English**

<br />

<img src="./docs/preview.png" alt="BrowserWheel Radial Menu Preview" width="380" />

</div>

---

## Table of Contents

- [Features](#features)
- [Quick Start](#quick-start)
- [Controls & Gestures](#controls--gestures)
- [Full HTTP & HTTPS Support](#full-http--https-support)
- [System Tray Menu](#system-tray-menu)
- [Build & Run Tests from Source](#build--run-tests-from-source)
- [Architecture & How It Works](#architecture--how-it-works)
- [Uninstall & Restore](#uninstall--restore)
- [License](#license)

---

## Features

1. **IME-Independent Global Hotkey (`Alt + \``)**
   - Uses a Win32 low-level keyboard hook (`WH_KEYBOARD_LL`) that reads the physical hardware scan code (`0x29`) alongside `VK_OEM_3` before IME processing.
   - Works reliably regardless of whether your keyboard is in English or Chinese IME mode (Microsoft Pinyin, Sogou, WeType, Rime, etc.), swallows stray keystrokes (never types `` ` `` or `·` into active apps), and suppresses Windows' Alt menu-bar focus activation on release.

2. **100 Hz Light-Gray Frosted Glass Rounded Wheel with Zero-Wobble Scaling**
   - Rendered via Win32 Per-Pixel Alpha layered windows (`UpdateLayeredWindow`) with full `PerMonitorV2` multi-monitor High-DPI scaling and zero focus stealing (`WS_EX_NOACTIVATE`).
   - **Rounded Frosted Acrylic Sectors**: Every browser block uses G1-tangent-continuous rounded corners with uniform parallel transparent gaps. Upon opening, BrowserWheel captures the live desktop pixels directly underneath and runs a fast multi-pass Gaussian-like blur clipped per sector, layered with a light-gray acrylic tint and specular glass rims.
   - **Sub-Pixel Trilinear Mipmap Icon Scaling**: Custom premultiplied-alpha trilinear mipmap blitter + `Stopwatch` delta-time damped easing eliminates GDI+ horizontal scanline quantization wobble (`< 0.01 px` centroid drift across enlargement). Icons scale smoothly from their exact geometric center up to **1.48×** on hover; release the hotkey to switch immediately.

3. **Automatic Discovery of All Installed Windows Browsers**
   - Scans `HKCU`, `HKLM` (both 64-bit and 32-bit `WOW6432Node`) under `StartMenuInternet`, `RegisteredApplications`, and common installation paths — automatically recognizing Chrome, Edge, Firefox, Brave, Opera, Opera GX, Vivaldi, Arc, Zen, Floorp, LibreWolf, Waterfox, Tor, 360, QQ Browser, Quark, Yandex, and more.
   - Extracts crisp **128×128** native icons via `PrivateExtractIcons`.
   - Hides legacy deprecated Internet Explorer on Windows 11 by default (toggleable in the tray menu) and supports manually adding custom/portable `.exe` browsers.

4. **Windows 10 & Windows 11 Compatible (Including 24H2–26H2 `UCPD.sys`)**
   - **Zero administrator privileges required** and never tampers with OS security drivers.
   - Legitimately registers itself in `HKCU` as a standard Windows Web Browser handler for `http`, `https`, `.htm`, and `.html`. After clicking **"Set default"** once in Windows Default Apps, every subsequent `Alt + \`` switch takes effect in **< 1 ms** — instantly routing links opened from any app (chats, IDEs, terminals, PDFs, Office, desktop shortcuts) to your chosen browser.

5. **Auto-Start by Default & Live Tray Feedback**
   - Automatically enables Windows login auto-start via `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (self-heals the path if you move the executable; toggleable anytime in the tray menu).
   - Dynamically updates the system tray icon to show the currently active default browser and displays a subtle non-activating confirmation HUD pill after switching.

6. **Ultra-Lightweight, Zero External Dependencies**
   - Pure C# + Win32 API targeting `.NET Framework 4.8` (pre-installed on every Windows 10/11 PC), producing a single ~`110 KB` portable executable.

---

## Quick Start

### Option 1: Download Prebuilt Binary (Recommended)

1. Download the latest `BrowserWheel.exe` from [Releases](https://github.com/JAHSEHXKYLE/BrowserWheel/releases) and place it in a permanent folder (e.g., `D:\Tools\BrowserWheel\`).
2. Double-click `BrowserWheel.exe`.
3. On first launch, click **"Open Windows Default Apps"** in the setup guide and click **"Set default"** once at the top of the Windows Settings page.
4. Once both `HTTP` and `HTTPS` indicators turn green in the guide window, close it and let BrowserWheel run quietly in the system tray.

### Option 2: Build from Source

No Visual Studio or .NET SDK installation is needed — Windows includes the C# compiler out of the box:

```powershell
git clone https://github.com/JAHSEHXKYLE/BrowserWheel.git
cd BrowserWheel
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The standalone binary will be built at `dist\BrowserWheel.exe`.

---

## Controls & Gestures

| Action | Result |
| --- | --- |
| **Hold `Alt + \``** | Summons the radial browser wheel around the cursor (any IME) |
| **Move mouse toward a browser sector** | Illuminates the rounded frosted card, smoothly enlarges the icon (`1.48×`, zero wobble), shows name in center |
| **Release hotkey** | Immediately sets the highlighted browser as the global default |
| **Hold `Alt`, tap `` ` ``, move mouse, release `Alt`** | Also works seamlessly like `Alt + Tab` single-hand selection |
| **Left-click a browser sector** | Immediately confirms and switches to that browser |
| **Return to center deadzone & release / `Esc` / Right-click** | Cancels without changing the default browser |

---

## Full HTTP & HTTPS Support

Windows 11 tracks default associations for `HTTP` and `HTTPS` separately (`UserChoice` / `UserChoiceLatest`).

- `BrowserWheel` mirrors Chrome (`ChromeHTML`) and Edge (`MSEdgeHTM`) with a complete `StartMenuInternet` + `Capabilities` + `ProgId\Application` registration schema, so clicking **"Set default"** in Windows Settings binds `HTTP`, `HTTPS`, `.htm`, and `.html` together.
- Both the setup guide and tray menu independently verify **`HTTP` and `HTTPS`** takeover status in real time:
  - Full takeover is reported only when **both** protocols point to `BrowserWheel`;
  - If only one protocol (e.g., `HTTPS`) was previously bound, BrowserWheel explicitly flags the missing protocol (`HTTP`) and provides a one-click jump directly to the Default Apps page to complete it.

---

## System Tray Menu

Right-click the system tray icon to:

- Inspect the active default browser and live `HTTP / HTTPS` takeover status
- Manually pick any detected browser from the quick-switch list
- **Rescan installed browsers** after installing a new browser
- **Add custom / portable browser...** (`.exe` file picker)
- Toggle **Start with Windows** (enabled by default)
- Toggle **Show bottom switch toast HUD** (enabled by default)
- Toggle **Hide legacy Internet Explorer** (enabled by default)
- Open **Windows Default Apps Settings**
- **Uninstall registry entries & exit**

---

## Build & Run Tests from Source

```powershell
# 1. Build standalone executable (generates resources\app.ico and dist\BrowserWheel.exe)
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 2. Compile and run all 47 automated self-tests
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$Src = Get-ChildItem .\src -Filter "*.cs" | ForEach-Object { $_.FullName }
& $Csc /nologo /target:exe /utf8output /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /out:.\SelfTest.exe /main:BrowserWheel.SelfTestRunner @Src .\tests\SelfTest.cs
.\SelfTest.exe
```

The automated test suite validates: config round-trip & default auto-start, IME-independent `VK_PROCESSKEY` / hardware scan code `0x29` detection, radial sector hit-testing across 2/3/4/6 browsers, rounded annular sector path geometry, 21-frame sub-pixel icon enlargement centroid drift (`< 0.05 px` zero-wobble check), Chrome/Edge/Firefox `http://` & `https://` command-line forwarding templates, dual `HTTP + HTTPS` takeover checks, installed browser discovery with 128×128 icon extraction, and frosted-glass radial menu rendering.

---

## Architecture & How It Works

```text
BrowserWheel/
├── app.manifest                 # PerMonitorV2 DPI awareness & asInvoker UAC manifest
├── BrowserWheel.csproj          # .NET Framework 4.8 project file
├── build.ps1                    # Zero-dependency build script using built-in csc.exe
├── docs/preview.png             # Radial wheel visual preview
├── resources/app.ico            # Multi-resolution (16–256px) vector app icon
├── src/
│   ├── Program.cs               # Entry: ultra-fast headless URL router vs single-instance tray app
│   ├── NativeMethods.cs         # Win32 P/Invoke (hooks, layered windows, DPI, icons, Shell Assoc)
│   ├── Models.cs                # BrowserInfo & UTF-8 JSON AppConfig persistence
│   ├── AppIconFactory.cs        # Vector app icon & dynamic active-browser tray icon builder
│   ├── BrowserDetector.cs       # Multi-source browser scanner & 128px high-res icon extractor
│   ├── BrowserSwitcher.cs       # HKCU browser registration, HTTP/HTTPS status & URL forwarding
│   ├── AutoStartManager.cs      # HKCU\...\Run auto-start manager with path self-healing
│   ├── KeyboardHookManager.cs   # WH_KEYBOARD_LL IME-independent Alt+` hold/release state machine
│   ├── RadialMenuForm.cs        # 60fps Per-Pixel Alpha radial menu with smooth icon scaling
│   ├── SwitchToastForm.cs       # Non-activating fading HUD switch confirmation pill
│   ├── SetupGuideForm.cs        # First-run setup wizard with live HTTP/HTTPS polling
│   └── TrayAppContext.cs        # System tray coordinator & context menu
└── tests/
    └── SelfTest.cs              # 44 automated tests & visual render snapshot verification
```

### Why Use an HKCU Browser Router Architecture?

Starting with Windows 11 24H2 / 25H2 / 26H2, Microsoft enforces **`UCPD.sys`** (UserChoice Protection Driver) and machine-bound `UserChoiceLatest` hashes, blocking third-party apps from silently rewriting `http`/`https` registry defaults.

`BrowserWheel` follows Microsoft's official browser registration contract:
1. Registers cleanly in `HKCU` as a standard Windows Web Browser (no UAC/admin required, zero kernel tampering);
2. Whenever any app opens an `http://`, `https://`, or `.html` target, Windows invokes `BrowserWheel.exe --open "<url>"`;
3. Before initializing any UI, the process reads `%LocalAppData%\BrowserWheel\config.json`, launches your selected browser with the exact URL and command template in **< 20 ms**, and exits immediately.

---

## Uninstall & Restore

Right-click the tray icon and choose **「卸载清理注册项并退出...」** (Uninstall registry entries & exit). BrowserWheel will:
1. Remove the `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\BrowserWheel` auto-start value;
2. Clean up all `HKCU` browser registration and ProgId keys;
3. Open Windows Default Apps so you can assign Chrome, Edge, or another browser directly;
4. Delete `BrowserWheel.exe` — nothing left behind.

---

## License

Released under the [MIT License](./LICENSE).
