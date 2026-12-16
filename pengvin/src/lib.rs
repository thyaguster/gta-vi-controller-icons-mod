//! Native Linux x86_64 `pengvin-mod` plugin porting `gta-vi-controller-icons-mod` (`Style::Pack`).
//!
//! Hooks `MOVIE_SLOT` (`base + 0x62f_3388`) via PengVIn's `Install::patch` and rewrites
//! Scaleform GFx prompt movies in memory using a `GTAICN03` `.art` pack (`xbox-ring.bin`
//! fallback embedded) and `ASSIGN_STRING` (`base + 0xeb_ba60`).

use std::ffi::{CStr, CString, c_char, c_void};
use std::mem::offset_of;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, AtomicU8, Ordering};
use std::sync::{Mutex, MutexGuard, OnceLock, PoisonError};

use larp_button_icons::gfx;
use larp_button_icons::prompts::{Refusal, pack};
use pengvin_mod::session::{Listeners, Session};
use pengvin_mod::{Callbacks, Host, Install};

const IMAGE_SIZE: u32 = 0x0b06_d000;
const TIMESTAMP: u32 = 1_794_606_036;
const MOVIE_SLOT: usize = 0x062f_3388;
const ASSIGN_STRING: usize = 0x00eb_ba60;

const TEXT_BUFFER_BYTES: usize = 512;
const LARGEST_MOVIE_BYTES: usize = 512 << 10;
const MOST_DRAWN: usize = 8;
const MOST_STORED: usize = 64;
const STRING_FLAG_MASK: usize = 3;
const STRING_TEXT_OFFSET_BYTES: usize = 12;

const EMBEDDED_XBOX_RING: &[u8] = include_bytes!("../assets/xbox-ring.bin");

#[repr(transparent)]
#[derive(Clone, Copy, Debug)]
struct UiString(usize);

#[repr(C)]
struct Location {
    kind: u32,
    name: UiString,
}

const _: () = assert!(offset_of!(Location, kind) == 0 && offset_of!(Location, name) == 8);

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Request {
    HandedOver,
    LoadedByAMovie,
}

impl TryFrom<u32> for Request {
    type Error = u32;

    fn try_from(kind: u32) -> Result<Self, u32> {
        match kind {
            0 => Ok(Self::HandedOver),
            3 => Ok(Self::LoadedByAMovie),
            other => Err(other),
        }
    }
}

type BuildAddress = unsafe extern "win64" fn(*mut c_void, *mut UiString, *const Location);
type AssignString = unsafe extern "win64" fn(*mut UiString, *const c_char);

struct Title {
    build_address: BuildAddress,
    assign_string: AssignString,
}

static HOST: OnceLock<Host> = OnceLock::new();
static TITLE: OnceLock<Title> = OnceLock::new();
static SERVED: AtomicBool = AtomicBool::new(false);
static WARNED: AtomicU8 = AtomicU8::new(0);

#[derive(Clone, Copy, Debug)]
enum Warning {
    Unreadable,
    NothingDrawn,
    TooManyMovies,
}

fn log_line(line: &str) {
    if let Some(host) = HOST.get() {
        host.log(line);
    }
}

fn warn_once(warning: Warning) {
    let bit = 1 << (warning as u8);
    if WARNED.fetch_or(bit, Ordering::Relaxed) & bit == 0 {
        log_line(&format!(
            "button-icons: {warning:?}; icon movie keeps its gamepad pictures"
        ));
    }
}

struct Drawn {
    original: Box<[u8]>,
    redrawn: &'static [u8],
}

struct Stored {
    tag: String,
    address: usize,
    len: usize,
    redrawn: &'static [u8],
}

struct Kept {
    drawn: Vec<Drawn>,
    refused: Vec<Box<[u8]>>,
    stored: Vec<Stored>,
}

static KEPT: Mutex<Kept> = Mutex::new(Kept {
    drawn: Vec::new(),
    refused: Vec::new(),
    stored: Vec::new(),
});

fn kept() -> MutexGuard<'static, Kept> {
    KEPT.lock().unwrap_or_else(PoisonError::into_inner)
}

#[derive(Debug, Default, PartialEq, Eq)]
struct Config {
    enabled: bool,
    style: String,
    art: Option<String>,
}

fn parse_config(raw: &str) -> Config {
    let mut style: Option<String> = None;
    let mut art: Option<String> = None;

    for raw_line in raw.trim_start_matches('\u{feff}').lines() {
        let line = raw_line.trim();
        if line.is_empty() || line.starts_with('#') || line.starts_with(';') || line.starts_with('[')
        {
            continue;
        }
        let Some((key, value)) = line.split_once('=') else {
            continue;
        };
        let key = key.trim();
        let value = value.trim();
        if key.eq_ignore_ascii_case("style") {
            style = Some(value.to_owned());
        } else if key.eq_ignore_ascii_case("art") && !value.is_empty() {
            art = Some(value.to_owned());
        }
    }

    let style_val = style.unwrap_or_else(|| "Pack".to_owned());
    let enabled = style_val.eq_ignore_ascii_case("pack");
    Config {
        enabled,
        style: style_val,
        art,
    }
}

unsafe fn cstr_to_path(ptr: *const c_char) -> Option<PathBuf> {
    if ptr.is_null() {
        return None;
    }
    let s = unsafe { CStr::from_ptr(ptr) }.to_str().ok()?;
    (!s.is_empty()).then(|| PathBuf::from(s))
}

enum ArtSource {
    File(PathBuf),
    Embedded,
}

fn load_art(ini_dir: Option<&Path>, data_dir: Option<&Path>, custom: Option<&str>) -> Option<(Vec<u8>, ArtSource)> {
    let mut candidates = Vec::new();
    if let Some(custom_path) = custom {
        let p = PathBuf::from(custom_path);
        if p.is_absolute() {
            candidates.push(p);
        } else {
            if let Some(dir) = ini_dir {
                candidates.push(dir.join(&p));
            }
            if let Some(dir) = data_dir {
                candidates.push(dir.join(&p));
            }
        }
    }
    for dir in [ini_dir, data_dir].into_iter().flatten() {
        candidates.push(dir.join("larp-button-icons.art"));
        candidates.push(dir.join("xbox-ring.bin"));
    }

    for path in candidates {
        if let Ok(bytes) = std::fs::read(&path) {
            return Some((bytes, ArtSource::File(path)));
        }
    }
    Some((EMBEDDED_XBOX_RING.to_vec(), ArtSource::Embedded))
}

fn init_common(
    host: Host,
    ini_path: *const c_char,
    data_dir: Option<&Path>,
    install: &mut Install,
) -> bool {
    let _ = HOST.set(host);

    if host.image_size != IMAGE_SIZE || host.timestamp != TIMESTAMP {
        host.log(&format!(
            "button-icons: unsupported title build (image_size={:#x}, timestamp={})",
            host.image_size, host.timestamp
        ));
        return false;
    }

    let ini_file = unsafe { cstr_to_path(ini_path) };
    let ini_dir = ini_file.as_deref().and_then(Path::parent);
    let config = match ini_file.as_deref().and_then(|p| std::fs::read_to_string(p).ok()) {
        Some(raw) => parse_config(&raw),
        None => parse_config(""),
    };

    if !config.enabled {
        host.log(&format!(
            "button-icons: style='{}' is disabled or unsupported on Linux (expected Style=Pack); retaining original artwork",
            config.style
        ));
        return false;
    }

    let Some((art_bytes, art_source)) = load_art(ini_dir, data_dir, config.art.as_deref()) else {
        host.log("button-icons: failed to locate artwork pack");
        return false;
    };
    if !pack::set(&art_bytes) {
        host.log("button-icons: artwork pack failed GTAICN03 validation");
        return false;
    }
    match art_source {
        ArtSource::File(path) => {
            host.log(&format!("button-icons: loaded art pack from {}", path.display()));
        }
        ArtSource::Embedded => {
            host.log("button-icons: loaded embedded fallback xbox-ring.bin pack");
        }
    }

    let Some(assign_string_addr) = host.base.checked_add(ASSIGN_STRING) else {
        host.log("button-icons: ASSIGN_STRING address overflow");
        return false;
    };
    let mut code_probe = [0u8; 4];
    if !host.read(assign_string_addr, &mut code_probe) {
        host.log("button-icons: ASSIGN_STRING is not readable");
        return false;
    }

    let Some(slot_addr) = host.base.checked_add(MOVIE_SLOT) else {
        host.log("button-icons: MOVIE_SLOT address overflow");
        return false;
    };
    let mut expected = [0u8; 8];
    if !host.read(slot_addr, &mut expected) {
        host.log("button-icons: failed to read MOVIE_SLOT");
        return false;
    }
    let build_address = usize::from_le_bytes(expected);
    if build_address == 0 {
        host.log("button-icons: MOVIE_SLOT pointer is null");
        return false;
    }

    let image_end = host.base.saturating_add(host.image_size as usize);
    let chained = !(host.base..image_end).contains(&build_address);

    // SAFETY: build_address and assign_string_addr use the title's Win64 ABI.
    let title = unsafe {
        Title {
            build_address: std::mem::transmute::<usize, BuildAddress>(build_address),
            assign_string: std::mem::transmute::<usize, AssignString>(assign_string_addr),
        }
    };
    if TITLE.set(title).is_err() {
        host.log("button-icons: hook already installed");
        return false;
    }

    let hook_ptr: BuildAddress = movie_address;
    let replacement = (hook_ptr as usize).to_le_bytes();
    // SAFETY: slot_addr is the 8-byte MOVIE_SLOT pointer in the idle title image.
    if !unsafe { install.patch(slot_addr, &expected, &replacement) } {
        host.log("button-icons: Install::patch refused MOVIE_SLOT update");
        return false;
    }

    host.log(&format!(
        "button-icons: staged Style=Pack hook at {slot_addr:#x} (chained={chained})"
    ));
    true
}

/// PengVIn v2 plugin entry point (preferred when exported).
#[unsafe(no_mangle)]
pub unsafe extern "C" fn pengvin_mod_v2(
    session: &Session,
    ini_path: *const c_char,
    install: &mut Install,
    _listeners: &mut Listeners,
) -> bool {
    let data_dir = if (session.size as usize) >= offset_of!(Session, data_dir) + size_of::<*const c_char>() {
        unsafe { cstr_to_path(session.data_dir) }
    } else {
        None
    };
    init_common(session.host, ini_path, data_dir.as_deref(), install)
}

/// PengVIn v1 plugin entry point (fallback compatibility).
#[unsafe(no_mangle)]
pub unsafe extern "C" fn pengvin_mod_v1(
    host: Host,
    ini_path: *const c_char,
    install: &mut Install,
    _callbacks: &mut Callbacks,
) -> bool {
    init_common(host, ini_path, None, install)
}

#[derive(Debug, PartialEq, Eq)]
struct InMemory<'a> {
    address: usize,
    len: usize,
    tag: &'a str,
}

impl<'a> InMemory<'a> {
    fn parse(text: &'a str) -> Option<Self> {
        let (fields, tag) = text.strip_prefix("memory:$")?.split_once(':')?;
        let mut fields = fields.split(',');
        let address = usize::from_str_radix(fields.next()?, 16).ok()?;
        let len: usize = fields.next()?.parse().ok()?;
        (address != 0 && (gfx::HEADER_BYTES..=LARGEST_MOVIE_BYTES).contains(&len)).then_some(Self {
            address,
            len,
            tag,
        })
    }
}

fn address_text(movie: &[u8], name: &str) -> Option<CString> {
    CString::new(format!(
        "memory:${:016X},{},0:darner:{name}",
        movie.as_ptr().addr(),
        movie.len()
    ))
    .ok()
}

struct UiText {
    bytes: [u8; TEXT_BUFFER_BYTES],
    len: usize,
}

impl UiText {
    fn as_str(&self) -> &str {
        self.bytes
            .get(..self.len)
            .and_then(|text| std::str::from_utf8(text).ok())
            .unwrap_or_default()
    }

    unsafe fn read(string: UiString) -> Option<Self> {
        let block = string.0 & !STRING_FLAG_MASK;
        if block == 0 {
            return None;
        }
        let from = block.checked_add(STRING_TEXT_OFFSET_BYTES)? as *const u8;
        let mut text = Self {
            bytes: [0; TEXT_BUFFER_BYTES],
            len: 0,
        };
        for at in 0..TEXT_BUFFER_BYTES {
            let byte = unsafe { from.add(at).read() };
            if byte == 0 {
                text.len = at;
                let valid = std::str::from_utf8(text.bytes.get(..at)?).is_ok();
                return (valid && at > 0).then_some(text);
            }
            *text.bytes.get_mut(at)? = byte;
        }
        None
    }
}

unsafe fn copy_of(memory: &InMemory) -> Option<Box<[u8]>> {
    let from = memory.address as *const u8;
    let header = unsafe { from.cast::<[u8; gfx::HEADER_BYTES]>().read_unaligned() };
    if !gfx::names_movie(&header, memory.len) {
        return None;
    }
    let mut copy = Vec::with_capacity(memory.len);
    unsafe {
        from.copy_to_nonoverlapping(copy.as_mut_ptr(), memory.len);
        copy.set_len(memory.len);
    }
    Some(copy.into_boxed_slice())
}

fn redrawn(original: Box<[u8]>) -> Option<&'static [u8]> {
    redrawn_with(original, |bytes| pack::redraw(bytes))
}

fn redrawn_rico(original: Box<[u8]>) -> Option<&'static [u8]> {
    redrawn_with(original, |bytes| pack::redraw_rico(bytes))
}

fn redrawn_with(
    original: Box<[u8]>,
    draw: impl FnOnce(&[u8]) -> Result<Vec<u8>, Refusal>,
) -> Option<&'static [u8]> {
    let drawn_before = |kept: &Kept| {
        kept.drawn
            .iter()
            .find(|drawn| drawn.original == original)
            .map(|drawn| drawn.redrawn)
    };
    {
        let kept = kept();
        if let Some(redrawn) = drawn_before(&kept) {
            return Some(redrawn);
        }
        if kept.refused.contains(&original) {
            return None;
        }
        if kept.drawn.len() >= MOST_DRAWN {
            drop(kept);
            warn_once(Warning::TooManyMovies);
            return None;
        }
    }
    let warning = match draw(&original) {
        Ok(drawn) => {
            let drawn = drawn.into_boxed_slice();
            let mut kept = kept();
            if let Some(redrawn) = drawn_before(&kept) {
                return Some(redrawn);
            }
            let redrawn: &'static [u8] = Box::leak(drawn);
            kept.drawn.push(Drawn { original, redrawn });
            drop(kept);
            log_line(&format!(
                "button-icons: redrew icon movie ({} bytes)",
                redrawn.len()
            ));
            return Some(redrawn);
        }
        Err(Refusal::NotIconMovie) => return None,
        Err(Refusal::Unreadable) => Warning::Unreadable,
        Err(Refusal::NothingDrawn) => Warning::NothingDrawn,
    };
    let mut kept = kept();
    if kept.refused.len() < MOST_DRAWN && !kept.refused.contains(&original) {
        kept.refused.push(original);
    }
    drop(kept);
    warn_once(warning);
    None
}

unsafe fn keep(memory: &InMemory) {
    let redrawn = unsafe { copy_of(memory) }.and_then(redrawn);
    let mut kept = kept();
    kept.stored.retain(|stored| stored.tag != memory.tag);
    let Some(redrawn) = redrawn else {
        return;
    };
    if kept.stored.len() >= MOST_STORED {
        kept.stored.remove(0);
    }
    kept.stored.push(Stored {
        tag: memory.tag.to_owned(),
        address: memory.address,
        len: memory.len,
        redrawn,
    });
}

fn served(memory: &InMemory) -> Option<&'static [u8]> {
    kept()
        .stored
        .iter()
        .find(|stored| {
            stored.tag == memory.tag && stored.address == memory.address && stored.len == memory.len
        })
        .map(|stored| stored.redrawn)
}

fn serve(title: &Title, out: *mut UiString, name: UiString, memory: &InMemory) {
    let Some(name_text) = (unsafe { UiText::read(name) }) else {
        return;
    };
    let name_str = name_text.as_str();
    let movie = match served(memory) {
        Some(movie) => movie,
        None if memory.tag.strip_prefix("pengvin:") == Some(name_str) => {
            let Some(redrawn) = (unsafe { copy_of(memory) }).and_then(redrawn_rico) else {
                return;
            };
            let mut kept = kept();
            kept.stored.retain(|stored| stored.tag != memory.tag);
            if kept.stored.len() >= MOST_STORED {
                kept.stored.remove(0);
            }
            kept.stored.push(Stored {
                tag: memory.tag.to_owned(),
                address: memory.address,
                len: memory.len,
                redrawn,
            });
            redrawn
        }
        None => return,
    };
    let Some(text) = address_text(movie, name_str) else {
        return;
    };
    unsafe { (title.assign_string)(out, text.as_ptr()) };
    if !SERVED.swap(true, Ordering::Relaxed) {
        log_line("button-icons: serving redrawn icon pack movie to title");
    }
}

extern "win64" fn movie_address(this: *mut c_void, out: *mut UiString, location: *const Location) {
    let Some(title) = TITLE.get() else {
        return;
    };
    unsafe { (title.build_address)(this, out, location) };
    if out.is_null() || location.is_null() {
        return;
    }
    let (Location { kind, name }, answer) =
        unsafe { (location.read_unaligned(), out.read_unaligned()) };
    let Ok(request) = Request::try_from(kind) else {
        return;
    };
    let Some(answer) = (unsafe { UiText::read(answer) }) else {
        return;
    };
    let Some(memory) = InMemory::parse(answer.as_str()) else {
        return;
    };
    match request {
        Request::HandedOver => unsafe { keep(&memory) },
        Request::LoadedByAMovie => serve(title, out, name, &memory),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use pengvin_mod::Hook;
    use std::sync::atomic::{AtomicUsize, Ordering};

    #[test]
    fn ini_parsing_accepts_pack_and_rejects_disabled_styles() {
        assert_eq!(
            parse_config(""),
            Config {
                enabled: true,
                style: "Pack".to_owned(),
                art: None,
            }
        );
        assert_eq!(
            parse_config("\u{feff}[ButtonIcons]\n# comment\nStyle = Pack\nart = xbox-ring.bin\n"),
            Config {
                enabled: true,
                style: "Pack".to_owned(),
                art: Some("xbox-ring.bin".to_owned()),
            }
        );
        assert!(!parse_config("style=Xbox").enabled);
        assert!(!parse_config("style=Off").enabled);
        assert!(!parse_config("style=Keyboard").enabled);
    }

    #[test]
    fn embedded_xbox_ring_pack_parses_cleanly() {
        assert!(pack::Pack::parse(EMBEDDED_XBOX_RING).is_some());
    }

    #[test]
    fn memory_string_roundtrips() {
        let movie = [1u8; 9];
        let text = address_text(&movie, "icons.gfx").unwrap();
        let parsed = InMemory::parse(text.to_str().unwrap()).unwrap();
        assert_eq!(parsed.address, movie.as_ptr().addr());
        assert_eq!(parsed.len, 9);
        assert_eq!(parsed.tag, "darner:icons.gfx");
    }

    #[test]
    fn init_stages_patch_and_allows_chained_non_title_pointer() {
        static PATCHED: AtomicUsize = AtomicUsize::new(0);
        static LOGS: Mutex<Vec<String>> = Mutex::new(Vec::new());

        // Allocate a dummy buffer large enough to hold ASSIGN_STRING and MOVIE_SLOT?
        // Instead, use a fake base and a custom Host::read that handles the two offsets.
        const FAKE_BASE: usize = 0x1_0000_0000;
        const CHAINED_HOOK: usize = 0x7fff_1234_5678;

        unsafe extern "C" fn mock_read(addr: usize, out: *mut u8, len: usize) -> bool {
            if addr == FAKE_BASE + ASSIGN_STRING && len == 4 {
                unsafe { out.copy_from_nonoverlapping([0x48, 0x89, 0x5c, 0x24].as_ptr(), 4) };
                return true;
            }
            if addr == FAKE_BASE + MOVIE_SLOT && len == 8 {
                unsafe {
                    out.copy_from_nonoverlapping(CHAINED_HOOK.to_le_bytes().as_ptr(), 8);
                }
                return true;
            }
            false
        }

        unsafe extern "C" fn mock_log(_ctx: usize, ptr: *const u8, len: usize) {
            let line = unsafe { std::str::from_utf8_unchecked(std::slice::from_raw_parts(ptr, len)) };
            LOGS.lock().unwrap().push(line.to_owned());
        }

        unsafe extern "C" fn mock_show(_ctx: usize, _panel: *const pengvin_mod::hud::Panel) {}

        unsafe extern "C" fn mock_stage(
            _ctx: *mut c_void,
            address: usize,
            expected: *const u8,
            len: usize,
            new: *const u8,
            hook: *const Hook,
        ) -> bool {
            assert_eq!(address, FAKE_BASE + MOVIE_SLOT);
            assert_eq!(len, 8);
            assert!(hook.is_null());
            let exp = unsafe { std::slice::from_raw_parts(expected, 8) };
            let rep = unsafe { std::slice::from_raw_parts(new, 8) };
            assert_eq!(usize::from_le_bytes(exp.try_into().unwrap()), CHAINED_HOOK);
            PATCHED.store(usize::from_le_bytes(rep.try_into().unwrap()), Ordering::SeqCst);
            true
        }

        let host = unsafe {
            Host::new(
                FAKE_BASE,
                IMAGE_SIZE,
                TIMESTAMP,
                0,
                mock_read,
                mock_log,
                mock_show,
            )
        };
        let mut install = unsafe { Install::new(std::ptr::null_mut(), mock_stage) };
        let mut callbacks = Callbacks::default();

        // Wrong build should be rejected cleanly before touching TITLE.
        let bad_host = unsafe {
            Host::new(
                FAKE_BASE,
                IMAGE_SIZE + 1,
                TIMESTAMP,
                0,
                mock_read,
                mock_log,
                mock_show,
            )
        };
        assert!(!unsafe { pengvin_mod_v1(bad_host, std::ptr::null(), &mut install, &mut callbacks) });

        // Valid build with chained non-title pointer should succeed.
        assert!(unsafe { pengvin_mod_v1(host, std::ptr::null(), &mut install, &mut callbacks) });
        assert_eq!(
            PATCHED.load(Ordering::SeqCst),
            movie_address as *const () as usize
        );
        assert!(LOGS.lock().unwrap().iter().any(|l| l.contains("chained=true")));
    }

    #[test]
    fn served_matches_stored_rico_tag_when_cached() {
        static FAKE_REDRAWN: &[u8] = b"GFX\x0b\x09\x00\x00\x00\x00";
        {
            let mut k = kept();
            k.stored.push(Stored {
                tag: "pengvin:icons.gfx".to_owned(),
                address: 0xDEAD_BEEF,
                len: 1024,
                redrawn: FAKE_REDRAWN,
            });
        }
        let rico_mem = InMemory {
            address: 0xDEAD_BEEF,
            len: 1024,
            tag: "pengvin:icons.gfx",
        };
        assert_eq!(served(&rico_mem), Some(FAKE_REDRAWN));
    }
}
