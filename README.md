# GTA VI Controller Icons Mod

A standalone Windows installer and DXGI artwork-replacement mod for **GTA VI (Xbox Series 1.0.2.1)** on **Larp** and **Darner** — with **Xbox**, **PlayStation**, **Nintendo Switch**, and **Keyboard + Mouse** button icons.

---

## Quick Installation Guide

1. **Download** `GTA_VI_Button_Icons_Installer.exe` from the [Latest Release](https://github.com/thyaguster/gta-vi-controller-icons-mod/releases/latest) and place it in any writable folder.
2. **Close the game** if it is running, then launch `GTA_VI_Button_Icons_Installer.exe`.
3. Click **Browse Folder…** and pick your GTA VI game folder (or your Larp / Darner folder — active engines including Darner's `Engine/current.json` are detected automatically, or use **Select engine…** to pick any `larp*.exe` / `darner*.exe`).
4. Pick your preferred style (**Xbox**, **PlayStation**, **Switch**, or **Keyboard + Mouse**) and click **Install**.
5. **Start the game** using your usual launcher (or click **Launch Game** to launch directly in Keyboard + Mouse mode).

> **Need to undo?** Close the game and click **Restore Icons** — your original DXGI / Menyoo DLL is restored byte-for-byte while keeping your saves, caches, and edited bindings intact.
>
> **Updating Menyoo or another `dxgi.dll` mod?** If a mod update overwrites `dxgi.dll`, just close the game, open this installer, and click **Install** again — it will automatically detect, back up, and re-chain the updated `dxgi.dll` with your button icons.

---

## Screenshots

### Main Installer (WebView2 · GTA VI Vice Theme)

| White / Solid / Text | Outline / Icons |
| --- | --- |
| ![Main Installer — White / Solid / Text](docs/installer-main.png) | ![Main Installer — Outline / Icons](docs/installer-ui-2.png) |

| Color / Pink | Ring / Classic / Mint |
| --- | --- |
| ![Main Installer — Color / Pink](docs/installer-ui-3.png) | ![Main Installer — Ring / Classic / Mint](docs/installer-ui-4.png) |

### All Icons Comparison Grid
![All Available GTA VI Button Icons](docs/all-icons.png)

### Bindings Editor (Darner & Native Larp)
![Bindings Editor](docs/bindings-editor.png)

### In-Game Screenshots (GTA VI · Xbox Series 1.0.2.1)

| PlayStation Classic | Keyboard + Mouse (Text) |
| --- | --- |
| ![PlayStation Classic In-Game](docs/ingame/ps-classic.jpg) | ![Keyboard + Mouse In-Game](docs/ingame/keyboard.jpg) |

| PlayStation Color | PlayStation White |
| --- | --- |
| ![PlayStation Color In-Game](docs/ingame/ps-color.jpg) | ![PlayStation White In-Game](docs/ingame/ps-white.jpg) |

| PlayStation Outline | Xbox Color |
| --- | --- |
| ![PlayStation Outline In-Game](docs/ingame/ps-outline.jpg) | ![Xbox Color In-Game](docs/ingame/xbox-color.jpg) |

| Xbox Color Ring | Keyboard + Mouse (Icons) |
| --- | --- |
| ![Xbox Color Ring In-Game](docs/ingame/xbox-ring.jpg) | ![Keyboard + Mouse Icons In-Game](docs/ingame/keyboard-icons.jpg) |

| Keyboard + Mouse (Pink) | Keyboard + Mouse (Mint) |
| --- | --- |
| ![Keyboard + Mouse Pink In-Game](docs/ingame/keyboard-pink.jpg) | ![Keyboard + Mouse Mint In-Game](docs/ingame/keyboard-mint.jpg) |

---

## Included Icon Packs

| Pack | Styles |
| --- | --- |
| **Xbox** | White, Outline, Color, Color Ring |
| **PlayStation** | White, Outline, PS Color, Classic |
| **Switch (Kenney)** | Solid, Outline (physical B/A/Y/X layout) |
| **Keyboard + Mouse** | Text, Icons (symbols), Pink, Mint — dynamically generated from Darner `bindings.ini`, native Larp `bindings.ini`, or Enhanced Larp `controls.ini` |

Each pack replaces **38 in-game GTA VI button & stick prompts** via a lightweight native DXGI proxy (`button-icons-dxgi.dll`). Existing DXGI mods (such as **Menyoo**) are automatically backed up and chained — never overwritten.

---

## Supported Engines & Keyboard/Mouse Bindings

- **Darner** (`darner.exe`, including `Engine/current.json` & shared `launcher-data` layouts):
  - Reads and edits `bindings.ini` using Darner's exact schema (`Sensitivity`, `DriverHandbrake`, 14 buttons, 10 axes, `Mouse1`–`Mouse5`, `WheelUp`/`WheelDown`).
  - Launches via `darner play` with `--set DARNER_PROMPTS=xbox`, `--set DARNER_MNK=1`, and `--set DARNER_MNK_BINDINGS=<path>` so F1 settings, saves, and shader caches are preserved.
- **Native Larp / CNF** (`larp.exe`, `larp-menyoo.exe`):
  - Reads and edits `bindings.ini` (`LARP_MNK_BINDINGS`), including `Sprint` / `SprintMode`.
- **Enhanced Larp**:
  - Reads `controls.ini` (`LARP_CONTROLS_INI`) and generates matching key/mouse prompts.
- **Bindings Editor (`Edit Bindings…`)**:
  - Validates edits against the selected engine's exact schema, backs up the original `bindings.ini`, saves the updated config and regenerated artwork atomically, rejects concurrent external edits, and rolls back on write failure.
  - Middle click (`Mouse3`), side buttons (`Mouse4`/`Mouse5`), and scroll wheel (`WheelUp`/`WheelDown`) each have distinct artwork; unbound buttons are never invented.

---

## Install Without Using the `.exe`

Prefer not to run the standalone `.exe`? Download **`GTA-VI-Controller-Icons-*-Source.zip`** from the [Latest Release](https://github.com/thyaguster/gta-vi-controller-icons-mod/releases/latest) and use either method below:

### Option A — PowerShell Script (Interactive or CLI)
1. Extract the Source ZIP and close the game.
2. Run the interactive prompt:
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\Configure-Button-Icons.ps1 -Interactive
   ```
   Or pass arguments directly (available packs: `xbox-white`, `xbox-outline`, `xbox-color`, `xbox-ring`, `ps-white`, `ps-outline`, `ps-color`, `ps-classic`, `switch-solid`, `switch-outline`, `keyboard-pc`):
   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\Configure-Button-Icons.ps1 `
     -Action Apply -EngineExe "C:\path\to\larp.exe" -GameExe "C:\path\to\game_scarlett_master.exe" `
     -Style PlayStation -ArtPack ps-classic
   ```
   Use `-Action Remove` to restore your original `dxgi.dll`.

### Option B — 100% Manual Copy (No Scripts, No `.exe`)
1. Close the game and open the folder containing `larp.exe` or `darner.exe`.
2. If a `dxgi.dll` already exists there (for example **Menyoo**), rename it to `button-icons-chain.dll`.
3. Copy `payload\button-icons-dxgi.dll` from the Source ZIP into that folder and rename it to `dxgi.dll`.
4. Open `assets\art-packs.zip`, extract your chosen `.bin` pack (for example `ps-classic.bin`) into that folder, and rename it to `larp-button-icons.art`.
5. Create a text file named `larp-button-icons.ini` in that folder containing:
   ```ini
   style=Pack
   pack=ps-classic
   ```
6. Start the game normally. *(To uninstall manually: delete `dxgi.dll`, `larp-button-icons.ini`, and `larp-button-icons.art`, then rename `button-icons-chain.dll` back to `dxgi.dll`.)*

---

## Linux / PengVIn (`Style=Pack`)

A native Linux `x86_64` `pengvin-mod` plugin (`pengvin/`) is available for **PengVIn** (`pengvin_mod_v2` / `pengvin_mod_v1`), porting `Style::Pack` (`xbox-ring` and any `GTAICN03` `.art` pack) without Windows dependencies.

### Build & Test (Linux)

Requires Rust (`x86_64-unknown-linux-gnu`) and a local checkout of PengVIn at `../PengVIn`:

```bash
cargo test --manifest-path pengvin/Cargo.toml
BUTTON_ICONS_PACK_FIXTURE="$(pwd)/pengvin/assets/xbox-ring.bin" cargo test --manifest-path native/Cargo.toml
cargo build --release --target x86_64-unknown-linux-gnu --manifest-path pengvin/Cargo.toml
```

Verify the exported ABI symbols:

```bash
nm -D pengvin/target/x86_64-unknown-linux-gnu/release/libgta_vi_button_icons.so | grep pengvin_mod
```

### Install into PengVIn's `asi` Folder

Configure `~/.config/PengVIn/config.toml` so `asi` is under `[dev]` and PengVIn's built-in `rico::prompts` (`key_prompts` / `icon_art`) is disabled under `[dev.rico]` (otherwise it overrides the plugin's redrawn icon movie and shows keyboard key caps in menus):

```toml
[dev]
asi = "/path/to/asi"

[dev.rico]
key_prompts = false
icon_art = false
```

Then copy the plugin into `/path/to/asi` either as a package subfolder (recommended) or as loose files:

- **Package subfolder** (`asi/button-icons/`):
  - `mod.toml` (`library = "libgta_vi_button_icons.so"`)
  - `libgta_vi_button_icons.so`
  - `libgta_vi_button_icons.ini` (`Style=Pack`)
  - `larp-button-icons.art` (e.g. `xbox-ring.bin` or another `.bin` from `assets/art-packs.zip`)
- **Loose files** (`asi/`):
  - `libgta_vi_button_icons.so`, `libgta_vi_button_icons.ini`, and `larp-button-icons.art` (or omit `.art` to use the embedded `xbox-ring.bin` fallback).

---

## Run or Build From Source

No Python, Rust, or .NET SDK is required to run the source installer on Windows:

1. Extract the **Source** ZIP (or clone this repo).
2. Double-click **`Install-Button-Icons.cmd`** — it compiles the WebView2 installer using Windows' built-in `.NET Framework 4.x` C# compiler (`csc.exe`) and opens it.
3. To build the standalone EXE manually:
   ```powershell
   .\Build.ps1 -OutDir .\dist
   ```
4. To run the automated test suite:
   ```powershell
   .\Test.ps1
   .\Test-Keyboards.ps1
   .\Test-DarnerBindings.ps1
   ```

---

## Security & Antivirus False Positives

Some automated security bots or antivirus heuristics may flag the standalone installer or DLL even though the mod is **100% open-source, offline, and makes zero network requests**:

- **DXGI proxy & memory hook (`native/`):** Like ReShade, Special K, and Menyoo, the native mod (`button-icons-dxgi.dll`, installed as `dxgi.dll`) chains the system/existing `dxgi.dll` and hooks the game's Scaleform GFx UI movie pointer in memory (`VirtualProtect`) solely to swap button prompt shapes.
- **Unsigned self-extracting `.exe`:** `GTA_VI_Button_Icons_Installer.exe` is an unsigned .NET executable that unpacks its bundled scripts and DLLs to a temporary folder at runtime and runs local PowerShell scripts with `-ExecutionPolicy Bypass`.
- **Full transparency & reproducible builds:** All Rust (`native/`), C# (`src/`), and PowerShell source code is included in this repository, and every push is built and tested automatically from source via [GitHub Actions](.github/workflows/build.yml). You can also audit the code and build both the native DLL and installer locally:
  ```powershell
  .\Build-Native.ps1
  .\Build.ps1 -OutDir .\dist
  ```

---

## Credits & Licenses

- **Installer & Keyboard Art Generator**: MIT License (see [LICENSE](LICENSE))
- **Native GFx Replacement Renderer (`native/`)**: Adapted from `gamingwithhomie/larp` and `Darner`, licensed under GPL-3.0-or-later (see [COPYING-GPL-3.0.txt](COPYING-GPL-3.0.txt))
- **Button Artwork**: Kenney Input Prompts, CC0 (`kenney.nl/assets/input-prompts`)
- **WebView2 Host**: Microsoft Edge WebView2 SDK, BSD-3-Clause (see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md))
- No game assets, game executables, or emulators are included.
