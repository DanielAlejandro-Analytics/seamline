<p align="center">
  <img src="ui/logo.png" width="88" alt="Wallpaper Align logo">
</p>

<h1 align="center">Wallpaper Align</h1>

<p align="center">
  <b>One wallpaper across all your monitors, lined up even when they don't match.</b><br>
  Different sizes, heights or scaling? The picture still flows straight across the seam.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&logoColor=white" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/version-3.0.0--alpha.10-F28C1B" alt="Version 3.0.0-alpha.10">
  <img src="https://img.shields.io/badge/price-free-2ea043" alt="Free">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0-blue" alt="License GPL-3.0"></a>
  <img src="https://img.shields.io/badge/AI-runs%20on%20your%20PC-8957e5" alt="Local AI">
</p>

<p align="center">
  <a href="https://github.com/kerfworks/wallpaper-align/releases/latest"><img src="https://img.shields.io/badge/Download%20for%20Windows-F28C1B?style=for-the-badge&logo=windows&logoColor=white" alt="Download for Windows"></a>
  &nbsp;
  <a href="https://ko-fi.com/seamline"><img src="https://img.shields.io/badge/Support%20on%20Ko--fi-FF5E5B?style=for-the-badge&logo=kofi&logoColor=white" alt="Support on Ko-fi"></a>
</p>

<p align="center">
  <a href="#why-wallpaper-align">Why</a> ·
  <a href="#features">Features</a> ·
  <a href="#download">Download</a> ·
  <a href="#faq">FAQ</a> ·
  <a href="#support">Support</a> ·
  <a href="CONTRIBUTING.md">Contributing</a> ·
  <a href="README.es.md">Español</a>
</p>

<p align="center">
  <img src="docs/images/hero.jpg" alt="One wallpaper spanning two monitors of different size and height">
</p>

## Why Wallpaper Align

Windows' **Span** mode lays one picture over the pixel grid of your desktop. If your monitors have different sizes, resolutions, scaling or sit at different heights, the image jumps at the seam: lines break, objects change size from one screen to the next.

Wallpaper Align places the picture in **real-world space** instead. Tell it how your screens sit on the desk once, and every wallpaper lines up.

<table>
  <tr>
    <td width="50%"><img src="docs/images/windows-span.jpg" alt="Windows Span: the bridge breaks at the seam"></td>
    <td width="50%"><img src="docs/images/wallpaper-align-span.jpg" alt="Wallpaper Align: the bridge continues across both screens"></td>
  </tr>
  <tr>
    <td align="center">Windows "Span"</td>
    <td align="center">Wallpaper Align</td>
  </tr>
</table>

## Features

<p align="center">
  <img src="docs/images/app-studio.jpg" alt="Wallpaper Align's studio: one image spanning a 2560×1440 and a 3840×2160 monitor at different heights">
</p>

- **Extended or per screen.** Span one image across every monitor, or give each one its own.
- **Calibration that sticks.** Height offset and bezel gap so the picture matches the physical desk, plus brightness, saturation, warmth and tint per display so both panels look the same.
- **Local AI enhance.** Upscale small images to fill large screens with four free models (Nomos8kSC by default). Runs on your GPU through Vulkan, offline, and opens a before/after slider when done.
- **Library and rotation.** Favorites, rotation by interval or by day and night, start with Windows in the tray.
- **Save as PNG.** Export the exact result without touching your desktop.
- **12 wallpapers included**, made to show off a continuous seam.
- **Seven languages:** English, Español, Português, Deutsch, Русский, 简体中文 and हिन्दी, chosen in the installer (or on first launch of the portable build).

<table>
  <tr>
    <td width="50%"><img src="docs/images/app-calibrate.jpg" alt="Calibrate displays: height, bezel and color per monitor"></td>
    <td width="50%"><img src="docs/images/enhance.jpg" alt="Standard upscale next to the Nomos8kSC enhance"></td>
  </tr>
  <tr>
    <td align="center">Calibrate each display once</td>
    <td align="center">Local AI enhance: standard upscale vs Nomos8kSC</td>
  </tr>
</table>

### Included wallpapers

<img src="docs/images/wallpapers.jpg" alt="The 12 included wallpapers">

## Download

Version **3.0.0-alpha.10** for Windows 10 and 11 (64-bit). This is an early preview: expect rough edges and please report what breaks.

| Package | Best for | Size |
|---|---|---|
| [**Installer** · WallpaperAlign-3.0.0-alpha.10-Setup.exe](https://github.com/kerfworks/wallpaper-align/releases/download/v3.0.0-alpha.10/WallpaperAlign-3.0.0-alpha.10-Setup.exe) | Installs for your user, no admin rights. Adds a Start menu entry and keeps your library in `Pictures\Wallpaper Align`. | 102 MB |
| [**Portable** · WallpaperAlign-3.0.0-alpha.10-portable.zip](https://github.com/kerfworks/wallpaper-align/releases/download/v3.0.0-alpha.10/WallpaperAlign-3.0.0-alpha.10-portable.zip) | Unzip and run. Pictures, settings and models stay in its folder. | 109 MB |

Both include the AI engine and the first-run tour. To check a download, compare it with [SHA256SUMS.txt](https://github.com/kerfworks/wallpaper-align/releases/download/v3.0.0-alpha.10/SHA256SUMS.txt) using `Get-FileHash <file>`.

## FAQ

**Does it need an account or internet?**
No. Wallpaper Align works offline and has no accounts, ads or tracking. The only connection it makes is the update check: once at launch and once a day it reads a small `latest.json` from this repository's releases, sending nothing about you or your PC. You can turn it off in Settings → Check for updates.

**How do updates work?**
The installed version updates itself: when a new version is out, Wallpaper Align offers it, downloads it, checks its signature and restarts. The portable version only tells you there is a new one and opens the download page. Copy the new files over your folder; your `Fondos` and `ajustes.json` stay.

**Are my pictures uploaded for the AI enhance?**
No. The models run on your own PC. Nothing leaves your computer.

**Will it mess with my desktop settings?**
It only sets the wallpaper through the Windows wallpaper API. If applying fails halfway, it restores the previous wallpapers.

**My monitors are side by side at the same height. Do I need it?**
If they also share size and scaling, Windows' Span works fine. Wallpaper Align shines when they don't, and still gives you the library, rotation and AI enhance.

## Support

Wallpaper Align is free and will stay free. If it makes your desk look better, you can [buy it a coffee on Ko-fi](https://ko-fi.com/seamline). Starring the repo, sharing it with someone who has two screens, or reporting a bug helps just as much.

<details>
<summary><b>Build from source</b></summary>
<br>

Windows x64, Rust with the `x86_64-pc-windows-gnu` toolchain, GCC UCRT64 and `windres`. From the repo root in PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-tauri.ps1   # app in native-dist\
. .\env.ps1
$env:RC = "windres"
cargo test --release --locked --manifest-path desktop/Cargo.toml
cargo clippy --release --locked --manifest-path desktop/Cargo.toml --all-targets -- -D warnings
powershell -NoProfile -ExecutionPolicy Bypass -File .\package.ps1       # installer and portable in paquetes\
```

`ui/` is the interface (HTML, CSS, JS), `desktop/` the Tauri 2 shell, `src/` the Rust rendering core. Contributing guide: [CONTRIBUTING.md](CONTRIBUTING.md) · Developer notes (Spanish): [docs/desarrollo.md](docs/desarrollo.md).
</details>

## Credits

Built together with [Claude](https://claude.com/claude-code), Anthropic's AI, which co-authored most of the code.

AI models: Nomos8kSC (CC BY 4.0), Real-ESRGAN x4plus, digital-art and upscayl-lite (BSD-3), run with [ncnn](https://github.com/Tencent/ncnn). Full notices in [LICENCIAS-TERCEROS.txt](LICENCIAS-TERCEROS.txt). Wallpaper Align itself is free software under the [GNU GPL v3](LICENSE): use it, study it, change it and share it, as long as what you share stays open too.
