# Changelog

All notable changes to **GTA VI Controller Icons Mod** are documented in this file.

## [Unreleased]

- **Native Linux `pengvin-mod` Plugin (`pengvin/`)**:
  - Added `gta-vi-button-icons-pengvin` (`cdylib` targeting `x86_64-unknown-linux-gnu`) exporting `pengvin_mod_v2` and `pengvin_mod_v1` for PengVIn's `asi` loader.
  - Gated Windows-only `windows-sys` dependencies and `image`/`proxy` modules in `native/` behind `#[cfg(windows)]` so `larp-button-icons` builds cleanly on Linux for `Style::Pack`.
  - Hooks `MOVIE_SLOT` (`base + 0x62f_3388`) via `Install::patch`, chains safely if already patched, calls `build_address` and `ASSIGN_STRING` (`base + 0xeb_ba60`) via `extern "win64" fn`, redraws `rico::prompts` controller alias ranges (`200+`, `400+`, `500+`, `600+`) in-place while preserving `100+` key caps, and loads `larp-button-icons.art` / `xbox-ring.bin` + `.ini` (`Style=Pack`) with an embedded `xbox-ring.bin` fallback.

---

## [v0.8.11] — 2026-12-10 (`68525b9`, `82c6074`, `3985311`)

- **Keyboard + Mouse `Text | Icons` + 16-Color Keycap Dropdown**:
  - Replaced fixed color pack buttons with a `Text | Icons` mode toggle plus a custom 2-column color selector (`White`, `Pink`, `Mint`, `Coral`, `Gold`, `Cyan`, `Orange`, `Lavender`, `Indigo`, `Lime`, `Peach`, `Cream`, `Crimson`, `Teal`, `Slate`, `Dark`) in `src/ui.html`, `src/KeyboardArt.cs`, `src/Backend.cs`, `src/WebViewForm.cs`, and `Configure-Button-Icons.ps1`.
  - Each color option renders a `15×15` mini SVG keycap showing that color's cap, symbol color, and first letter (`W`, `P`, `M`, `C`, etc.).
  - Supports `keyboard-pc-<color>` and `keyboard-icons-<color>` alongside legacy aliases (`keyboard-pc`, `keyboard-icons`, `keyboard-pink`, `keyboard-mint`, `keyboard-auto`, `keyboard-white`), with live on-demand previews (`previewKeyboard`) and gallery integration (`getAllGalleries`).
- **Prominent `dxgi.dll` Change Warning + One-Click Re-install**:
  - `Backend.cs` and `Configure-Button-Icons.ps1` report `dxgiChanged` and `dxgiExternalUpdate` during inspection and allow `Apply` to restore a missing `dxgi.dll`.
  - `src/ui.html` and `src/IconsForm.cs` show an amber warning banner inside the top engine panel with a **`Re-install <Style> Icons`** button, switch the status pill to **`Re-install needed`**, and highlight the active card button in gold.
- **UI Layout & Safe Restore Fixes**:
  - Tightened vertical spacing and action-bar wrapping in `src/ui.html` so the bottom status box is not clipped at default window sizes.
  - Safe icon restore and force proxy removal improvements (`3985311`).
  - Added local-only unpacked folders (`all-icon-resources/`, `assets/art-packs/`, `assets/kenney-input-prompts/`) to `.gitignore`.

## [v0.8.9] — 2026-12-08 (`a2a092c`, `3bf26a5`, `4e1486f`)

- Replaced `keyboard-coral` with `keyboard-mint` (`#40E4C4` Vice Mint keycaps + dark symbols, preserving high-contrast red mouse highlights).
- Updated `README.md` and `docs/` with all four `v0.8.9` main installer views (`docs/installer-main.png`, `docs/installer-ui-2.png`, `docs/installer-ui-3.png`, `docs/installer-ui-4.png`), `docs/bindings-editor.png`, and `Pink` / `Mint` in-game screenshots (`docs/ingame/keyboard-pink.jpg`, `docs/ingame/keyboard-mint.jpg`).

## [v0.8.8] — 2026-12-07 (`37071cd`)

- Replaced slot-colored `Vice` / `Dark` keyboard themes with uniform full-keyboard **Pink** (`keyboard-pink`) and **Coral** (`keyboard-coral`) keycap sets so keycap color no longer depends on controller slot mapping.

## [v0.8.7] — 2026-12-07 (`0637146`, `bf5d047`)

- Added `RecolorSprite` flood-fill sprite recoloring in `src/KeyboardArt.cs` and fixed `WriteIcon` 2-color GFx quantization (bucket-averaged RGB + contrast-weighted secondary color selection so thin symbols like Space stay sharp).
- Added Keyboard + Mouse `Icons` in-game screenshot (`docs/ingame/keyboard-icons.jpg`).

## [v0.8.6] — 2026-12-07 (`462ae69`)

- Auto-cleaned stale `dxgi_chain.dll`, `dxgi_orig.dll`, and `dxgi.dll.bak` self-copies containing `LarpButtonIconsMarker` left behind by external installers (e.g. Menyoo v3.1.8+) in `src/Backend.cs` and `Configure-Button-Icons.ps1`.

## [v0.8.5] — 2026-12-07 (`9716846`, `44f8761`)

- Fixed recursive 3-way DXGI chain stack overflow (`0xC00000FD`) in `native/src/proxy.rs` by checking `CHAIN_BASE` / `CHAIN_SIZE` in export thunks so callbacks originating inside `button-icons-chain.dll` route directly to `System32\dxgi.dll`.
- Added Keyboard `Text | Icons` toggle (`keyboard-pc` vs `keyboard-icons` using Kenney symbol glyphs for `Enter`, `Tab`, `Shift`, `Space`, `Backspace`).

## [v0.8.4] — 2026-12-07 (`e03e99e`, `4ae0fdf`, `69fd58c`)

- Auto-detected and re-chained updated external `dxgi.dll` proxies (e.g. Menyoo updates) on `Apply` instead of failing checksum validation.
- Documented Menyoo re-chaining and no-EXE installation options (PowerShell CLI and manual copy) in `README.md`.

## [v0.8.3] — 2026-12-07 (`fa217a3`, `ff7bdb9`, `28adc80`, `1b75de3`)

- Replaced PowerShell runtime spawning in the GUI installer with pure C# `Backend.cs` (`System.IO.Compression`, `JavaScriptSerializer`, native Win32/PE checks), eliminating false-positive AV triggers.
- Switched to SDK-style `.csproj` builds (`src/KeyboardArt.csproj`, `src/Installer.csproj`) targeting `.NET Framework 4.8` with NuGet `Microsoft.Web.WebView2`.
- Removed all tracked `.dll` / `.exe` binaries from `main` (pure-source repository) and added `.github/workflows/build.yml` to compile native Rust + C#, run all tests, and publish GitHub Releases automatically on `v*` tags.

## [v0.8.2] — 2026-12-07 (`bb00b71`)

- Added **`Select Game…`** button in the UI (`WebViewForm.cs` / `ui.html`) for setups where the Larp/Darner engine lives in a different directory from `game_scarlett_master.exe`.

## [v0.8.1] — 2026-12-07 (`6a88580`)

- Added **PlayStation Classic** (`ps-classic`) pack.
- Adjusted Kenney keyboard/mouse/shoulder hold-ring clearance (`KeyboardArt.cs`).
- Added custom Vice `installer-resources/app.ico`, aligned adaptive UI, sticky action bar, and initial `docs/ingame/` screenshots.

## [v0.8.0] — 2026-12-07 (`d8d1405`)

- Added full **Darner** engine support (`darner-settings.txt` activation: `DARNER_MNK=1`, `DARNER_BINDINGS_ONLY=1`, `DARNER_CONTROLS` Auto coexistence, `DARNER_PROMPTS=xbox`), NVIDIA preflight integration (`Run-Larp-With-Icons.ps1`), and separate **`Restore Input Settings`** (`RestoreInput`).

## [v0.7.0] — 2026-12-07 (`2e27dc4`)

- Initial WebView2 GTA VI Vice UI, Darner & native Larp `bindings.ini` parsing/editor, and high-DPI icon pack generation.
