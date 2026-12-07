# Source and licensing

The standalone native icon mod is GPL-3.0-or-later. Full corresponding source
is in `native/`; license text is in `COPYING-GPL-3.0.txt`.

The GFx parser, input-control labels, prompt renderer, font outlines interface,
and movie-address hook were adapted from gamingwithhomie/larp, revision
`459db1396fe1703265add4bccf81753bbd016c0c` (GPL-3.0-or-later):
https://github.com/gamingwithhomie/larp

Vendored source: `native/src/gfx.rs`, `pad.rs`, `prompts.rs`, and `prompts/`.
That project's font/prompt work credits Darner; retained attribution includes
tyr0nsur/Darner, GPL-3.0-or-later. Modifications adapt the hook to a separate
DLL, checked image discovery, atomic pointer replacement, and diagnostics.
Other native files are new standalone loader/proxy code, GPL-3.0-or-later.

Rust dependency versions and checksums are recorded in `native/Cargo.lock`.
Their license expressions: windows-sys/windows-link (MIT OR Apache-2.0),
tracing/tracing-core/tracing-attributes/tracing-log/tracing-subscriber (MIT),
thiserror/thiserror-impl, proc-macro2, quote, syn, once_cell, cfg-if, pin-project-lite,
smallvec, thread_local (MIT OR Apache-2.0), log (MIT OR Apache-2.0),
lazy_static/sharded-slab (MIT OR Apache-2.0), nu-ansi-term (MIT),
unicode-ident (MIT OR Apache-2.0 AND Unicode-3.0). Their original notices are
included in `dependency-licenses/` in distribution archives.
The optional locked dependency valuable is MIT; its workspace license is from
tokio-rs/valuable revision `9efc29b6e58cef28f6566a47aa7e142a55fead77`.

The independently written C# GUI and PowerShell installer scripts are MIT
(see `LICENSE`). They do not contain code or assets from the UFC installer.
No engine executable, game files, original icon artwork, decryption keys,
Menyoo DLL, or private input-bridge implementation is distributed.

UI reference: UFC Controller Icons Mod, Copyright (c) 2026 Parsectagon Contributors (MIT).
Kenney Input Prompts PNGs: Creative Commons CC0 1.0 Universal, https://kenney.nl/assets/input-prompts .
These are the only source PNGs used; no EA/UFC game art is included.


## Microsoft WebView2 SDK

The desktop installer hosts Microsoft Edge WebView2 using the official Microsoft.Web.WebView2 binaries (Microsoft.Web.WebView2.Core.dll, Microsoft.Web.WebView2.WinForms.dll, WebView2Loader.dll), licensed under the BSD-3-Clause license (see payload/webview2/LICENSE-WebView2.txt).
