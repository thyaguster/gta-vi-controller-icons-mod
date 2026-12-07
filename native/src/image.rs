//! Checked access to the already mapped title, without an engine-side patch.
use std::{ffi::c_void, sync::atomic::{AtomicUsize, Ordering}};
use windows_sys::Win32::System::Memory::{VirtualProtect, VirtualQuery, MEMORY_BASIC_INFORMATION, MEM_COMMIT, PAGE_GUARD, PAGE_NOACCESS};

pub const IMAGE_SIZE: usize = 0xb06d000;
pub const TIMESTAMP: u32 = 1794606036;
pub const MOVIE_SLOT: u32 = 0x62f3388;
pub const ASSIGN_STRING: u32 = 0xebba60;

#[derive(Debug, thiserror::Error)]
#[error("title image access refused: {0}")]
pub struct SlotError(pub &'static str);

pub struct LoadedImage { base: usize, code: Vec<(usize, usize)> }

pub fn readable(address: usize, len: usize) -> bool {
    let Some(end) = address.checked_add(len) else { return false; };
    let mut at = address;
    while at < end {
        let mut info = MEMORY_BASIC_INFORMATION::default();
        if unsafe { VirtualQuery(at as *const c_void, &mut info, size_of::<MEMORY_BASIC_INFORMATION>()) } == 0
            || info.State != MEM_COMMIT || info.Protect & (PAGE_GUARD | PAGE_NOACCESS) != 0 { return false; }
        let Some(next) = (info.BaseAddress as usize).checked_add(info.RegionSize) else { return false; };
        if next <= at { return false; }
        at = next;
    }
    true
}

impl LoadedImage {
    /// Validates prepared PE metadata and section bounds before accepting a module.
    pub unsafe fn identify(base: usize) -> Option<Self> {
        if !readable(base, 4096) { return None; }
        let head = unsafe { std::slice::from_raw_parts(base as *const u8, 4096) };
        let u16at = |p| head.get(p..p+2).map(|s| u16::from_le_bytes(s.try_into().unwrap()));
        let u32at = |p| head.get(p..p+4).map(|s| u32::from_le_bytes(s.try_into().unwrap()));
        if u16at(0)? != 0x5a4d { return None; }
        let pe = u32at(60)? as usize;
        if pe > 3072 || u32at(pe)? != 0x4550 || u16at(pe+4)? != 0x8664
            || u32at(pe+8)? != TIMESTAMP || u32at(pe+24+56)? as usize != IMAGE_SIZE { return None; }
        let count = u16at(pe+6)? as usize;
        let section = pe+24+u16at(pe+20)? as usize;
        let mut code = Vec::new();
        for i in 0..count {
            let p = section.checked_add(i*40)?;
            let rva = u32at(p+12)? as usize;
            let len = u32at(p+8)? as usize;
            if rva.checked_add(len)? > IMAGE_SIZE { return None; }
            if u32at(p+36)? & 0x20000000 != 0 { code.push((rva,rva+len)); }
        }
        let result = Self { base, code };
        result.code_address(ASSIGN_STRING).ok()?;
        Some(result)
    }
    pub fn base(&self) -> usize { self.base }
    pub fn code_address(&self, rva: u32) -> Result<usize, SlotError> {
        let r = rva as usize;
        if !self.code.iter().any(|&(a,b)| r>=a && r<b) || !readable(self.base+r,1) {
            return Err(SlotError("address is not title code"));
        }
        Ok(self.base+r)
    }
    pub unsafe fn read_pointer(&self, rva:u32) -> Result<usize,SlotError> {
        if rva != MOVIE_SLOT || !readable(self.base+rva as usize,8) { return Err(SlotError("invalid movie slot")); }
        Ok(unsafe { (&*((self.base+rva as usize) as *const AtomicUsize)).load(Ordering::Acquire) })
    }
    /// Compare-exchange preserves another mod's hook and publishes initialized hook state.
    pub unsafe fn replace_pointer(&self, rva:u32, before:usize, after:usize) -> Result<(),SlotError> {
        if rva != MOVIE_SLOT { return Err(SlotError("invalid movie slot")); }
        let slot = (self.base+rva as usize) as *const AtomicUsize;
        let mut protection=0;
        if unsafe { VirtualProtect(slot.cast(),8,0x04,&mut protection) } == 0 { return Err(SlotError("cannot protect movie slot")); }
        let result=unsafe { (&*slot).compare_exchange(before,after,Ordering::AcqRel,Ordering::Acquire) };
        let mut ignored=0;
        unsafe { VirtualProtect(slot.cast(),8,protection,&mut ignored); }
        result.map(|_| ()).map_err(|_| SlotError("another hook changed the movie slot"))
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test] fn unreadable_and_overflowing_ranges_are_rejected() {
        assert!(!readable(0,8)); assert!(!readable(usize::MAX-2,8));
        let bytes=[0u8;4096]; assert!(unsafe { LoadedImage::identify(bytes.as_ptr() as usize) }.is_none());
    }
}
