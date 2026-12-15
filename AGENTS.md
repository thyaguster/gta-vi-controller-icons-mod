# Agent & Maintainer Guide (`AGENTS.md`)

This file documents the repository architecture, build/test workflow, and standing rules so any coding agent (e.g. Codex) or contributor can pick up work cleanly.

---

## 1. Repository Architecture

- **Native DXGI Proxy (`native/`)**: Rust crate (`cdylib`, `x86_64-pc-windows-msvc`) compiling to `payload/button-icons-dxgi.dll`.
  - `native/src/proxy.rs`: Exports `dxgi.dll` thunks, chains external proxies (`button-icons-chain.dll`, e.g. Menyoo) with a return-address range check (`CHAIN_BASE`/`CHAIN_SIZE`) to prevent recursive loops (`0xC00000FD`), and falls back to `System32\dxgi.dll`.
  - `native/src/prompts/pack.rs`: Parses `GTAICN03` vector packs (`larp-button-icons.art`, 1–3 solid RGBA layers of twip rectangles per icon ID) and replaces shapes in GTA VI's GFx prompt movie.
  - `windows-sys` and `image`/`proxy` are gated under `#[cfg(windows)]` so `larp-button-icons` also compiles as an `rlib` on Linux.
- **Native Linux PengVIn Plugin (`pengvin/`)**: Rust crate (`cdylib`/`rlib`, `x86_64-unknown-linux-gnu`) compiling to `pengvin/target/x86_64-unknown-linux-gnu/release/libgta_vi_button_icons.so`.
  - `pengvin/src/lib.rs`: Exports `pengvin_mod_v2` and `pengvin_mod_v1`, hooks `MOVIE_SLOT` (`base + 0x62f_3388`) via `Install::patch` (chaining safely if already patched), invokes `build_address` and `ASSIGN_STRING` (`base + 0xeb_ba60`) via `extern "win64" fn`, and loads `Style=Pack` + `.art` from next to the `.so` or `Session.data_dir` with an embedded `pengvin/assets/xbox-ring.bin` fallback.
- **Keyboard & Pack Generator (`src/KeyboardArt.cs`, `src/KeyboardArt.csproj`)**:
  - Compiles to `payload/KeyboardArt.dll` (`net48`).
  - Parses Darner `bindings.ini` (`Darner`), native Larp `bindings.ini` (`Native`), and Enhanced Larp `controls.ini` (`Read`).
  - Generates `GTAICN03` packs and PNG previews (`face`, `controls`, `all`) from `assets/kenney-input-prompts.zip` across `Text`/`Icons` modes and 16 uniform keycap colors (`ResolveColor`, `RecolorSprite`, `WriteIcon`).
- **Installer & Pure-C# Backend (`src/Installer.csproj`)**:
  - `src/Installer.cs`: Extracts embedded `payload.zip` into `installer-resources/<hash>/`, initializes WebView2 DLL resolution, and handles CLI flags (`--self-check`, `--inspect-to-report`, `--render-ui`, `--render-gallery-ui`, `--render-bindings-ui`).
  - `src/Backend.cs`: Pure-C# implementation of `Inspect`, `Apply`, `Remove`, `SaveBindings`, `RestoreInput`, and `PreviewKeyboard` (no `powershell.exe` child calls from the GUI).
  - `src/WebViewForm.cs` & `src/ui.html`: Primary WebView2 UI (GTA VI Vice theme) + custom keycap color dropdown + `dxgi.dll` change warning banner + bindings editor modal.
  - `src/IconsForm.cs` & `src/BindingsEditor.cs`: Classic WinForms fallback UI if WebView2 Runtime is unavailable.
- **PowerShell CLI, Launcher & Packager**:
  - `Configure-Button-Icons.ps1`: Standalone PowerShell CLI backend mirroring `Backend.cs` (note: keep `[ValidatePattern]` on `-ArtPack` in sync with `Backend.TryParseKeyboardPack`, e.g. `^([a-z]+-[a-z]+(-[a-z]+)?)?$`).
  - `Run-Larp-With-Icons.ps1`: Installed launcher wrapper (`Launch-Larp-Button-Icons.cmd`) validating `settings.json` and `bindings.ini` hashes before launching Larp or Darner.
  - `Prepare-Keyboards.ps1`: Updates `assets/art-packs.zip` and `assets/art-catalog.json` with baseline keyboard packs (`keyboard-auto`, `keyboard-pc`, `keyboard-icons`, `keyboard-pink`, `keyboard-mint`).
  - `Build.ps1` / `Build-Native.ps1` / `Package.ps1`: Build scripts.
- **CI / Release (`.github/workflows/build.yml`)**:
  - Runs on `windows-latest` for pushes to `main`, PRs, and `v*` tags.
  - Builds native Rust DLL (`Build-Native.ps1`), builds `GTA_VI_Button_Icons_Installer.exe` (`Build.ps1`), runs all 3 PowerShell test suites, packages release ZIPs + `SHA256SUMS.txt` (`Package.ps1`), and publishes a GitHub Release on `v*` tags.

---

## 2. Local Toolchain & Build Notes

- **Installed locally**: `.NET SDK` (`dotnet`), Windows PowerShell 5.1, Python 3 + Pillow, `git`, `gh` CLI.
- **Rust (`cargo.exe`)**: Not required locally unless editing `native/`. GitHub Actions compiles `native/` on `windows-latest`. To build `Build.ps1` locally without `cargo.exe`, `payload/button-icons-dxgi.dll` and `payload/payload-manifest.json` must be present on disk (e.g. synced from the latest CI release).
- **Locked EXE on rebuild**: If `GTA_VI_Button_Icons_Installer.exe` is open, stop it before running `Build.ps1 -OutDir .`:
  ```powershell
  Get-Process -Name 'GTA_VI_Button_Icons_Installer' -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep -Milliseconds 300
  .\Build.ps1 -OutDir .
  ```
- **Visual UI verification**: Use `Start-Process ... -Wait` because `GTA_VI_Button_Icons_Installer.exe` is a `WinExe`:
  ```powershell
  Start-Process -FilePath .\GTA_VI_Button_Icons_Installer.exe -ArgumentList '--render-ui', 'ui-check.png' -Wait
  ```

---

## 3. Automated Tests

Always run all three suites against an isolated scratch directory (`-WorkRoot`) — **never** point tests at real game/engine directories:

```powershell
.\Test-Keyboards.ps1 -WorkRoot .\keyboard-tests
.\Test-DarnerBindings.ps1 -WorkRoot .\keyboard-tests
.\Test.ps1 -WorkRoot .\installer-tests
```

---

## 4. Standing Conventions & Release Checklist

1. **Zero tracked binaries on `main`**: Never commit `.dll`, `.exe`, `.so`, or `.dylib` files (enforced via `.gitignore`; `git ls-files | Where-Object { $_ -match '\.(dll|exe|so|dylib)$' }` must return 0 lines).
2. **Keep `Backend.cs` and `Configure-Button-Icons.ps1` in parity**: Both implement `Inspect`, `Apply`, `Remove`, `SaveBindings`, and `RestoreInput` (`Test.ps1` exercises `Configure-Button-Icons.ps1`, while the GUI runs `Backend.cs`).
3. **Update `CHANGELOG.md` for every change**: Document all user-facing features, bug fixes, and schema/pack changes under `[Unreleased]` or the new version heading.
4. **Release bump**: Before tagging `vX.Y.Z`, update both `src/AssemblyInfo.cs` (`X.Y.Z.0`) and `Package.ps1` (`GTA-VI-Controller-Icons-vX.Y.Z` and `version='X.Y.Z'`), run the full test suite, commit, and push `main` + annotated tag `vX.Y.Z`.
