# Contributing to Wallpaper Align

Thank you for helping make Wallpaper Align better. Whether you want to translate a few strings, test on a multi-monitor setup we do not own, report a bug, or send a small pull request, your help is welcome.

## Ways to help

1. **Add or improve a translation** — Wallpaper Align currently ships in 7 languages (`es`, `en`, `pt`, `de`, `ru`, `zh`, `hi`).
2. **Test on different hardware** — Clean Windows 10 or 11 installs, AMD or Intel Vulkan GPUs, 3+ monitor desks, mixed portrait/landscape layouts, and sleep/resume cycles.
3. **Report bugs** — Use the [bug report form](.github/ISSUE_TEMPLATE/bug_report.yml) and include your monitor resolutions, DPI scaling, and physical layout.
4. **Submit code PRs** — Small, focused changes are easiest to review and merge.

## Adding a new language

1. Open `ui/lang.js`, copy the `"en"` object under a new ISO language code key (for example `"fr"`, `"ja"`, or `"ko"`), and translate every key.
2. Add `['<code>', '<Native Name>']` to `languageNames` in `ui/app.js`.
3. *(Optional, for the NSIS installer)* Add the NSIS language name to `bundle.windows.nsis.languages` in `desktop/tauri.bundle.json` and map it in `desktop/nsis/hooks.nsh`.
4. Launch the app locally and verify that no buttons, labels, calibration controls, or tour dialogs clip or overflow.

## Repository layout

- `src/` — `wallpaper-align-core` Rust rendering and resampling core (`lib.rs`, `filter.rs`, `ffi.rs`), with pixel/geometry tests in `tests/pixels.rs`.
- `desktop/src/` — Tauri 2 desktop shell (`main.rs`, `render.rs`, `wallpaper.rs`, `ai.rs`, `startup.rs`).
- `ui/` — Vanilla HTML, CSS, and JavaScript frontend (`index.html`, `app.js`, `studio.css`, `lang.js`, `tour.js`).
- `samples/` — The 12 bundled continuous wallpapers.

## Building and testing on Windows x64

Requirements: Windows x64, Rust with the `x86_64-pc-windows-gnu` toolchain, GCC UCRT64, and `windres`. From the repository root in PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-tauri.ps1
. .\env.ps1
$env:RC = "windres"
cargo test --release --locked
cargo test --release --locked --manifest-path desktop/Cargo.toml
cargo clippy --release --locked --manifest-path desktop/Cargo.toml --all-targets -- -D warnings
```

## Project guardrails

- **Offline-first and zero telemetry:** `ui/` runs under a strict CSP with no external network requests. Only Rust performs the optional update check (`latest.json`) and opens whitelisted external links (`LINKS` in `desktop/src/main.rs`).
- **Keep translations in sync:** Any new UI string must be added to every supported language in `ui/lang.js`.
- **AI model licensing:** Models bundled or accepted by `desktop/src/ai.rs` must use permissive, commercial-compatible licenses (such as CC BY 4.0, BSD-3, or MIT) and carry verified SHA-256 hashes. Non-commercial (`NC`) weights cannot be included.
- **AI-assisted contributions:** AI-assisted PRs are welcome (Wallpaper Align itself was built with Claude), as long as you have tested your changes locally and can explain what they do.

## License

By contributing, you agree that your contributions will be licensed under the [GNU GPL v3](LICENSE).
