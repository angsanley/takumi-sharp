use std::{
    cell::RefCell,
    collections::HashMap,
    ffi::{CStr, CString},
    sync::{LazyLock, RwLock},
};

use takumi::prelude::{
    Cache, FontResource, Fonts, ImageCacheMode, Node, OutputFormat, Quality, RenderOptions,
};

static GLOBAL_FONTS: LazyLock<RwLock<Fonts>> = LazyLock::new(Default::default);

thread_local! {
    // Per thread, so concurrent failures cannot free or replace each other's message.
    static LAST_ERROR: RefCell<Option<CString>> = const { RefCell::new(None) };
}

fn set_last_error(err: impl std::fmt::Display) {
    let message = CString::new(err.to_string().replace('\0', "")).unwrap();
    LAST_ERROR.set(Some(message));
}

/// The viewport for the image renderer.
#[repr(C)]
#[derive(Debug, Clone, Copy)]
pub struct Viewport {
    /// The width of the viewport in pixels, or -1 for none/auto.
    pub width: i32,
    /// The height of the viewport in pixels, or -1 for none/auto.
    pub height: i32,
    /// The font size in pixels, used for em and rem units.
    pub font_size: f32,
    /// The device pixel ratio
    pub device_pixel_ratio: f32,
}

impl From<Viewport> for takumi::prelude::Viewport {
    fn from(value: Viewport) -> Self {
        // A negative dimension means none/auto.
        Self::new((
            u32::try_from(value.width).ok(),
            u32::try_from(value.height).ok(),
        ))
        .with_font_size(value.font_size)
        .with_device_pixel_ratio(value.device_pixel_ratio)
    }
}

#[repr(u8)]
pub enum ImageFormat {
    /// An Image in PNG Format
    Png,

    /// An Image in JPEG Format
    Jpeg,

    /// An Image in lossless WEBP Format
    WebP,

    /// An Image in ICO Format, at most 256 pixels on a side
    Ico,
}

/// `quality` is `None` for the default: 75 for JPEG, lossless for WebP.
fn output_format(format: ImageFormat, quality: Option<Quality>) -> OutputFormat {
    match (format, quality) {
        (ImageFormat::Png, _) => OutputFormat::Png,
        (ImageFormat::Jpeg, quality) => OutputFormat::Jpeg {
            quality: quality.unwrap_or_default(),
        },
        (ImageFormat::WebP, Some(quality)) => OutputFormat::WebP { quality },
        (ImageFormat::WebP, None) => OutputFormat::WebPLossless,
        (ImageFormat::Ico, _) => OutputFormat::Ico,
    }
}

/// Encoded image bytes that nodes reference by `src`.
#[repr(C)]
pub struct ImageResource {
    /// The `src` to match, as a null-terminated C string.
    pub src: *const std::ffi::c_char,
    /// The encoded image bytes.
    pub data: *const u8,
    /// The length of `data` in bytes.
    pub len: usize,
}

/// Renders a JSON node tree and encodes it.
///
/// # Safety
///
/// - `node_str` must be null or a valid null-terminated C string pointer.
/// - Every pointer in `images` must be valid.
unsafe fn render_encoded(
    node_str: *const std::ffi::c_char,
    viewport: Viewport,
    format: OutputFormat,
    images: &[ImageResource],
) -> Result<Vec<u8>, Box<dyn std::error::Error>> {
    if node_str.is_null() {
        return Err("node_str is null".into());
    }

    let node: Node = serde_json::from_str(CStr::from_ptr(node_str).to_str()?)?;
    let mut sources = HashMap::new();
    for image in images {
        let src = CStr::from_ptr(image.src).to_str()?;
        let data = if image.len == 0 {
            &[]
        } else {
            std::slice::from_raw_parts(image.data, image.len)
        };
        let source = Cache::shared()
            .decode_image(data, ImageCacheMode::Auto)
            .map_err(|e| format!("Failed to load image '{src}': {e}"))?;
        sources.insert(src.into(), source);
    }

    // A cheap snapshot, so a font can load while this renders.
    let fonts = GLOBAL_FONTS.read().unwrap().clone();
    let image = takumi::render(
        RenderOptions::builder()
            .viewport(viewport.into())
            .node(node)
            .fonts(&fonts)
            .images(sources)
            .build(),
    )?;

    let mut bytes = Vec::new();
    takumi::write_image(&image, &mut bytes, format)?;
    Ok(bytes)
}

/// Loads and stores font data into the global font context.
///
/// # Safety
///
/// - `data` must be a valid pointer to a byte array of at least `len` bytes.
/// - The data must remain valid for the duration of this call.
#[no_mangle]
pub unsafe extern "C" fn global_font_context_load_and_store(data: *const u8, len: usize) -> bool {
    let data_arr = unsafe { std::slice::from_raw_parts(data, len) };
    match GLOBAL_FONTS.write().unwrap().register(FontResource::new(data_arr)) {
        // takumi accepts a truncated font but finds no faces in it.
        Ok(families) if families.is_empty() => set_last_error("The font has no usable faces"),
        Ok(_) => return true,
        Err(e) => set_last_error(e),
    }
    false
}

/// Returns the last error that occurred on the calling thread, or null.
///
/// # Safety
///
/// - The returned pointer is valid until the next failed call on the same thread.
#[no_mangle]
pub unsafe extern "C" fn get_last_error() -> *const std::ffi::c_char {
    LAST_ERROR.with_borrow(|error| error.as_ref().map_or(std::ptr::null(), |message| message.as_ptr()))
}

/// Renders a node to an encoded image. Returns null on failure, see `get_last_error`.
///
/// # Safety
///
/// - `node_str` must be a valid null-terminated C string pointer.
/// - `quality` is 0 to 100 for JPEG and lossy WebP, or -1 for the format's default.
/// - `images` must point to `images_len` valid entries, it may be null when `images_len` is 0.
/// - `out_len` must be a valid pointer, it receives the length of the returned buffer.
/// - The returned buffer must be released with `free_image`.
#[no_mangle]
pub unsafe extern "C" fn render_image(
    node_str: *const std::ffi::c_char,
    viewport: Viewport,
    format: ImageFormat,
    quality: i32,
    images: *const ImageResource,
    images_len: usize,
    out_len: *mut usize,
) -> *mut u8 {
    let quality = u8::try_from(quality).ok().map(Quality::new);
    let images = if images_len == 0 {
        &[]
    } else {
        unsafe { std::slice::from_raw_parts(images, images_len) }
    };

    match unsafe { render_encoded(node_str, viewport, output_format(format, quality), images) } {
        Ok(bytes) => {
            let bytes = bytes.into_boxed_slice();
            unsafe { *out_len = bytes.len() };
            Box::into_raw(bytes).cast()
        }
        Err(e) => {
            set_last_error(e);
            std::ptr::null_mut()
        }
    }
}

/// Releases a buffer returned by `render_image`.
///
/// # Safety
///
/// - `data` and `len` must come from a single `render_image` call, and be freed only once.
#[no_mangle]
pub unsafe extern "C" fn free_image(data: *mut u8, len: usize) {
    drop(unsafe { Box::from_raw(std::ptr::slice_from_raw_parts_mut(data, len)) });
}

#[cfg(test)]
mod tests {
    use super::*;

    const SVG: &[u8] = b"<svg xmlns='http://www.w3.org/2000/svg' width='64' height='64'><circle cx='32' cy='32' r='30' fill='red'/></svg>";

    fn render(format: OutputFormat, data: Option<&[u8]>) -> Result<Vec<u8>, String> {
        let viewport = Viewport { width: 64, height: 64, font_size: 16.0, device_pixel_ratio: 1.0 };
        let images: Vec<_> = data
            .map(|data| ImageResource { src: c"a.svg".as_ptr(), data: data.as_ptr(), len: data.len() })
            .into_iter()
            .collect();
        let node = c"{\"type\":\"image\",\"src\":\"a.svg\",\"width\":64,\"height\":64}";
        unsafe { render_encoded(node.as_ptr(), viewport, format, &images) }.map_err(|e| e.to_string())
    }

    #[test]
    fn draws_images_by_src() {
        assert_ne!(render(OutputFormat::Png, Some(SVG)), render(OutputFormat::Png, None));
        assert!(render(OutputFormat::Png, Some(b"junk")).unwrap_err().contains("a.svg"));
        assert!(render(OutputFormat::Png, Some(b"")).is_err());
    }

    #[test]
    fn quality_picks_the_encoder() {
        let quality = |q| Some(Quality::new(q));
        assert_eq!(output_format(ImageFormat::WebP, None), OutputFormat::WebPLossless);
        assert_eq!(output_format(ImageFormat::Jpeg, None), OutputFormat::Jpeg { quality: Quality::new(75) });
        let low = render(output_format(ImageFormat::Jpeg, quality(1)), Some(SVG)).unwrap();
        let high = render(output_format(ImageFormat::Jpeg, quality(100)), Some(SVG)).unwrap();
        assert!(low.len() < high.len());
    }
}
