//! Standalone icon-art replacement. No engine binary or game artwork is included.
extern crate self as larp_core;
extern crate self as larp_formats;
extern crate self as larp_loader;
pub mod gfx;
pub mod pad;
pub mod prompts;
#[cfg(windows)]
mod image;
#[cfg(windows)]
mod proxy;
#[cfg(windows)]
pub use image::{LoadedImage, SlotError};
