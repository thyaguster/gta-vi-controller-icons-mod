//! DXGI forwarding and startup for the separate icon mod.
use std::{ffi::c_void, os::windows::ffi::OsStrExt, path::PathBuf, sync::{Once, OnceLock, atomic::{AtomicUsize,Ordering}}, time::{Duration,Instant}};
use windows_sys::Win32::{Foundation::CloseHandle, System::{LibraryLoader::{GetModuleFileNameW, GetProcAddress, LoadLibraryW, DisableThreadLibraryCalls}, SystemInformation::GetSystemDirectoryW, ProcessStatus::K32EnumProcessModules, Threading::{CreateThread,GetCurrentProcess}}};
use crate::{image, prompts::{self,Style}};

static MODULE: AtomicUsize=AtomicUsize::new(0);
static INIT: Once=Once::new();
static FOLDER: OnceLock<PathBuf>=OnceLock::new();
static PRIMARY: AtomicUsize=AtomicUsize::new(0);
static CHAIN_BASE: AtomicUsize=AtomicUsize::new(0);
static CHAIN_SIZE: AtomicUsize=AtomicUsize::new(0);

fn folder()->Option<&'static PathBuf> {
    if let Some(path)=FOLDER.get(){return Some(path);}
    let mut text=[0u16;32768];
    let len=unsafe { GetModuleFileNameW(MODULE.load(Ordering::Acquire) as _,text.as_mut_ptr(),text.len() as u32) } as usize;
    if len==0 || len>=text.len(){return None;}
    let path=PathBuf::from(String::from_utf16_lossy(&text[..len]));
    let _=FOLDER.set(path.parent()?.to_owned()); FOLDER.get()
}
unsafe fn load(path:&std::path::Path)->*mut c_void {
    let wide:Vec<_>=path.as_os_str().encode_wide().chain(Some(0)).collect();
    unsafe { LoadLibraryW(wide.as_ptr()) }
}

unsafe fn image_size(module: *mut c_void) -> usize {
    if module.is_null() { return 0; }
    let base = module as *const u8;
    let mz = unsafe { u16::from_le_bytes([*base, *base.add(1)]) };
    if mz != 0x5a4d { return 0; }
    let pe = unsafe { u32::from_le_bytes([*base.add(60), *base.add(61), *base.add(62), *base.add(63)]) } as usize;
    if pe < 64 || pe > 0x10000 { return 0; }
    let sig = unsafe { u32::from_le_bytes([*base.add(pe), *base.add(pe + 1), *base.add(pe + 2), *base.add(pe + 3)]) };
    if sig != 0x4550 { return 0; }
    unsafe { u32::from_le_bytes([*base.add(pe + 24 + 56), *base.add(pe + 24 + 57), *base.add(pe + 24 + 58), *base.add(pe + 24 + 59)]) as usize }
}

extern "system" fn initialize() {
    INIT.call_once(|| {
        let mut sys=[0u16;32768];
        let n=unsafe { GetSystemDirectoryW(sys.as_mut_ptr(),sys.len() as u32) } as usize;
        if n==0 || n>=sys.len(){return;}
        let real=unsafe { load(&PathBuf::from(String::from_utf16_lossy(&sys[..n])).join("dxgi.dll")) };
        if real.is_null(){return;}
        let mut primary=real;
        if let Some(dir)=folder(){
            let chain=dir.join("button-icons-chain.dll");
            if chain.is_file(){
                let module=unsafe { load(&chain) };
                if !module.is_null() && module as usize != MODULE.load(Ordering::Relaxed)
                    && unsafe { GetProcAddress(module,c"CreateDXGIFactory1".as_ptr().cast()).is_some() } {
                    primary=module;
                    let sz=unsafe { image_size(module) };
                    if sz>0 {
                        CHAIN_BASE.store(module as usize,Ordering::Release);
                        CHAIN_SIZE.store(sz,Ordering::Release);
                    }
                } else { tracing::error!("Button Icons: existing DXGI mod could not be loaded; using system DXGI"); }
            }
        }
        PRIMARY.store(primary as usize,Ordering::Release);
        let resolve_primary=|name:&[u8]|unsafe { GetProcAddress(primary,name.as_ptr()).or_else(||GetProcAddress(real,name.as_ptr())).map_or(0,|f|f as usize) };
        let resolve_real=|name:&[u8]|unsafe { GetProcAddress(real,name.as_ptr()).map_or(0,|f|f as usize) };
        set_exports(&resolve_primary,&resolve_real);
    });
}

// Every export tail-jumps without guessing undocumented DXGI signatures. All
// Win64 register/stack arguments, including XMM0..3, survive lazy initialization.
// If a chained DXGI mod (e.g. Menyoo) calls back into our dxgi.dll, the return
// address falls inside [CHAIN_BASE .. CHAIN_BASE + CHAIN_SIZE) and we forward
// directly to System32\dxgi.dll to prevent infinite recursion.
macro_rules! exports {
    ($(($name:ident,$slot:ident,$real_slot:ident)),* $(,)?)=>{
        $(static $slot:AtomicUsize=AtomicUsize::new(0);
        static $real_slot:AtomicUsize=AtomicUsize::new(0);
        #[unsafe(no_mangle)] #[unsafe(naked)]
        pub unsafe extern "system" fn $name(){core::arch::naked_asm!(
            "mov rax, [rip + {slot}]", "test rax, rax", "jnz 2f",
            "sub rsp, 0x88",
            "mov [rsp+0x20], rcx", "mov [rsp+0x28], rdx", "mov [rsp+0x30], r8", "mov [rsp+0x38], r9",
            "movdqu [rsp+0x40], xmm0", "movdqu [rsp+0x50], xmm1", "movdqu [rsp+0x60], xmm2", "movdqu [rsp+0x70], xmm3",
            "call {init}",
            "mov rcx, [rsp+0x20]", "mov rdx, [rsp+0x28]", "mov r8, [rsp+0x30]", "mov r9, [rsp+0x38]",
            "movdqu xmm0, [rsp+0x40]", "movdqu xmm1, [rsp+0x50]", "movdqu xmm2, [rsp+0x60]", "movdqu xmm3, [rsp+0x70]",
            "add rsp, 0x88", "mov rax, [rip + {slot}]", "test rax, rax", "jz 3f",
            "2:",
            "mov r10, [rsp]",
            "sub r10, [rip + {chain_base}]",
            "cmp r10, [rip + {chain_size}]",
            "jae 4f",
            "mov rax, [rip + {real_slot}]",
            "test rax, rax",
            "jz 3f",
            "4:",
            "jmp rax",
            "3:", "mov eax, 0x80004001", "ret",
            slot=sym $slot, real_slot=sym $real_slot,
            chain_base=sym CHAIN_BASE, chain_size=sym CHAIN_SIZE,
            init=sym initialize,
        );})*
        fn set_exports(resolve_primary:&dyn Fn(&[u8])->usize,resolve_real:&dyn Fn(&[u8])->usize){
            $(
                $real_slot.store(resolve_real(concat!(stringify!($name),"\0").as_bytes()),Ordering::Release);
                $slot.store(resolve_primary(concat!(stringify!($name),"\0").as_bytes()),Ordering::Release);
            )*
        }
    };
}
exports! {
 (CreateDXGIFactory,F0,R0),(CreateDXGIFactory1,F1,R1),(CreateDXGIFactory2,F2,R2),
 (ApplyCompatResolutionQuirking,F3,R3),(CompatString,F4,R4),(CompatValue,F5,R5),
 (DXGID3D10CreateDevice,F6,R6),(DXGID3D10CreateLayeredDevice,F7,R7),(DXGID3D10GetLayeredDeviceSize,F8,R8),(DXGID3D10RegisterLayers,F9,R9),
 (DXGIDeclareAdapterRemovalSupport,F10,R10),(DXGIDumpJournal,F11,R11),(DXGIGetDebugInterface1,F12,R12),(DXGIReportAdapterConfiguration,F13,R13),
 (PIXBeginCapture,F14,R14),(PIXEndCapture,F15,R15),(PIXGetCaptureState,F16,R16),(SetAppCompatStringPointer,F17,R17),(UpdateHMDEmulationStatus,F18,R18),
}

#[unsafe(no_mangle)] pub extern "system" fn LarpButtonIconsMarker()->u32{0x00020000}
/// Keep the user's existing Menyoo host-input bridge working through this shim.
#[unsafe(no_mangle)] pub extern "system" fn MenyooDX12CaptureInputV1()->u32 {
    initialize();
    let primary=PRIMARY.load(Ordering::Acquire) as *mut c_void;
    if primary.is_null(){return 0;}
    let Some(f)= (unsafe {GetProcAddress(primary,c"MenyooDX12CaptureInputV1".as_ptr().cast())}) else {return 0;};
    let call:extern "system" fn()->u32=unsafe {std::mem::transmute(f)};call()
}

fn read_style(config:&str)->Result<Option<Style>, &'static str>{
    let value=config.lines().find_map(|line|line.trim().strip_prefix("style=")).ok_or("style missing")?.trim();
    match value { "Pack"=>Ok(Some(Style::Pack)),"Xbox"=>Ok(None),"PlayStation"=>Ok(Some(Style::PlayStation)),"Keyboard"=>Ok(Some(Style::KeyCaps)),_=>Err("unknown style") }
}

unsafe extern "system" fn worker(_: *mut c_void)->u32 {
    let Some(dir)=folder() else {return 0;};
    if let Ok(file)=std::fs::OpenOptions::new().create(true).append(true).open(dir.join("larp-button-icons.log")) {
        let _=tracing_subscriber::fmt().with_ansi(false).with_writer(std::sync::Mutex::new(file)).try_init();
    }
    let config=std::fs::read_to_string(dir.join("larp-button-icons.ini")).unwrap_or_default();
    let style=match read_style(config.trim_start_matches('\u{feff}')) {
        Ok(Some(style))=>style,
        Ok(None)=>{tracing::info!("Button Icons: Xbox selected; original game artwork retained");return 0;},
        Err(error)=>{tracing::error!(error,"Button Icons: invalid configuration; leaving game unchanged");return 0;}
    };
    if style==Style::Pack {
        let art=std::fs::read(dir.join("larp-button-icons.art")).unwrap_or_default();
        if !prompts::pack::set(&art){tracing::error!("Button Icons: selected artwork is missing or invalid; game left unchanged");return 0;}
    }
    tracing::info!(?style,"Button Icons 0.3.0: waiting for supported title image");
    let start=Instant::now();
    while start.elapsed()<Duration::from_secs(180) {
        let mut modules=[std::ptr::null_mut();1024];let mut bytes=0;
        if unsafe {K32EnumProcessModules(GetCurrentProcess(),modules.as_mut_ptr(),size_of_val(&modules) as u32,&mut bytes)}!=0 {
            for module in modules.iter().take((bytes as usize/size_of::<usize>()).min(modules.len())) {
                let Some(image)=(unsafe {image::LoadedImage::identify(*module as usize)}) else {continue;};
                let Ok(pointer)=(unsafe {image.read_pointer(image::MOVIE_SLOT)}) else {continue;};
                let Some(offset)=pointer.checked_sub(image.base()).and_then(|v|u32::try_from(v).ok()) else {continue;};
                if image.code_address(offset).is_err(){continue;}
                // State is fully initialized before an atomic compare-exchange.
                let offsets=prompts::HookOffsets {movie_address_builder:prompts::PointerOffset(image::MOVIE_SLOT),string_assign:prompts::CodeOffset(image::ASSIGN_STRING)};
                match unsafe {prompts::hook::install(&image,offsets,style)} {
                    Ok(())=>tracing::info!(?style,"Button Icons: artwork hook installed; waiting for icon movie"),
                    Err(error)=>tracing::error!(%error,"Button Icons: hook refused; original artwork retained"),
                }
                return 0;
            }
        }
        std::thread::sleep(Duration::from_millis(10));
    }
    tracing::warn!("Button Icons: supported title not found in 180 seconds; no artwork replaced");0
}

#[unsafe(no_mangle)] pub extern "system" fn DllMain(module:*mut c_void,reason:u32,_:*mut c_void)->i32{
    if reason==1{
        MODULE.store(module as usize,Ordering::Release);
        // No file IO, loader calls, Rust thread initialization or waits under
        // loader lock. The worker starts once the loader releases that lock.
        unsafe {
            DisableThreadLibraryCalls(module);
            let thread=CreateThread(std::ptr::null(),0,Some(worker),std::ptr::null(),0,std::ptr::null_mut());
            if !thread.is_null(){CloseHandle(thread);}
        }
    }
    1
}

#[cfg(test)] mod tests {
    use super::*;
    #[test] fn choices_are_explicit_and_unknown_values_do_not_patch(){
        assert_eq!(read_style("style=Xbox"),Ok(None));
        assert_eq!(read_style("style=PlayStation"),Ok(Some(Style::PlayStation)));
        assert_eq!(read_style("style=Keyboard"),Ok(Some(Style::KeyCaps)));
        assert!(read_style("style=auto").is_err());assert!(read_style("").is_err());
    }
}
