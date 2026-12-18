use crate::{Frame, View, render};

/// # Safety
/// The caller must lock two disjoint buffers for the entire call. The input is
/// read-only and the output exclusively writable. Strides are positive bytes.
/// Pointers are never retained and all workers join before returning.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn wallpaper_align_render_v1(
    src: Frame,
    input: *const u8,
    dst: Frame,
    output: *mut u8,
    view: View,
) -> i32 {
    std::panic::catch_unwind(|| {
        let (Some(n), Some(m)) = (src.len_bytes(), dst.len_bytes()) else {
            return 1;
        };
        if input.is_null() || output.is_null() {
            return 1;
        }
        // SAFETY: GDI+ locks last until this synchronous call returns.
        let source = unsafe { std::slice::from_raw_parts(input, n) };
        // SAFETY: The caller allocated a fresh destination for this operation.
        let target = unsafe { std::slice::from_raw_parts_mut(output, m) };
        match render(source, src, target, dst, view) {
            Ok(()) => 0,
            Err(_) => 2,
        }
    })
    .unwrap_or(3)
}
