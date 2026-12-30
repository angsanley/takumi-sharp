use std::{
    cell::RefCell,
    collections::HashMap,
    ffi::{CStr, CString},
    sync::{Arc, LazyLock, RwLock},
};

use serde::Deserialize;
use serde_json::value::RawValue;
use takumi::prelude::{
    AnimatedGifOptions, AnimatedPngOptions, AnimatedWebpOptions, AnimationFormat, Cache, ColorScheme,
    DitheringAlgorithm, FontFamily, FontOverride, FontResource, FontSource, FontStyle, Fonts,
    FromCssStr, GraphemeImages, ImageCacheMode, ImageSource, Lang, Node, OutputFormat, Quality,
    RenderOptions, SequentialScene, SvgOptions, Viewport,
};

static GLOBAL_FONTS: LazyLock<RwLock<Fonts>> = LazyLock::new(|| RwLock::new(embedded_fonts()));

/// The font upstream's bindings embed, which draws text no loaded font covers.
fn embedded_fonts() -> Fonts {
    let geist = FontSource::from_static(include_bytes!("../assets/geist-latin-wght-300-800.ttf"));
    let geist = FontResource::new(geist).override_info(FontOverride {
        family_name: Some("Geist".into()),
        ..Default::default()
    });
    Fonts::with_system_fonts([geist]).expect("the embedded font is valid")
}

thread_local! {
    // Per thread, so concurrent failures cannot free or replace each other's message.
    static LAST_ERROR: RefCell<Option<CString>> = const { RefCell::new(None) };
}

fn set_last_error(err: impl std::fmt::Display) {
    let message = CString::new(err.to_string().replace('\0', "")).unwrap();
    LAST_ERROR.set(Some(message));
}

/// What `render` returns: an encoded image or animation, an SVG document, or the layout or needs as JSON.
#[derive(Clone, Copy, Deserialize)]
#[serde(rename_all = "camelCase")]
enum Output {
    Png,
    Jpeg,
    Webp,
    Ico,
    Svg,
    Layout,
    Needs,
    AnimatedWebp,
    Apng,
    Gif,
}

#[derive(Deserialize)]
struct Request<'a> {
    output: Output,
    /// One scene, or more for an animation.
    #[serde(borrow)]
    scenes: Vec<Scene<'a>>,
    options: Options,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Scene<'a> {
    /// Parsed on its own, so the request around it does not use up serde_json's nesting limit.
    #[serde(borrow)]
    node: &'a RawValue,
    duration_ms: u32,
}

/// The options of upstream's bindings, plus `fontSize`.
#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Options {
    width: Option<i32>,
    height: Option<i32>,
    font_size: f32,
    device_pixel_ratio: f32,
    quality: Option<u8>,
    lossless: Option<bool>,
    #[serde(default)]
    draw_debug_border: bool,
    #[serde(default)]
    dithering: DitheringAlgorithm,
    #[serde(default)]
    time_ms: i64,
    #[serde(default)]
    fps: u32,
    #[serde(default)]
    grapheme_images: GraphemeImages,
    #[serde(default)]
    css: Vec<String>,
    font_families: Option<Vec<String>>,
    lang: Option<String>,
    #[serde(default)]
    color_scheme: ColorScheme,
}

type Images = HashMap<Arc<str>, ImageSource>;
type Error = Box<dyn std::error::Error>;

impl Options {
    fn viewport(&self) -> Viewport {
        // A negative dimension means none/auto.
        let size = |value: Option<i32>| value.and_then(|value| u32::try_from(value).ok());
        Viewport::new((size(self.width), size(self.height)))
            .with_font_size(self.font_size)
            .with_color_scheme(self.color_scheme)
    }

    fn lang(&self) -> Result<Option<Lang>, Error> {
        Ok(self.lang.as_deref().map(Lang::parse).transpose()?)
    }

    fn raster<'f>(&self, node: Node, images: Images, fonts: &'f Fonts) -> Result<RenderOptions<'f>, Error> {
        Ok(RenderOptions::builder()
            .viewport(self.viewport().with_device_pixel_ratio(self.device_pixel_ratio))
            .draw_debug_border(self.draw_debug_border)
            .dithering(self.dithering)
            .time_ms(self.time_ms.max(0) as u64)
            .font_families(self.font_families.clone().map(FontFamily::from_names))
            .lang(self.lang()?)
            .images(images)
            .grapheme_images(self.grapheme_images.clone())
            .stylesheet(Cache::shared().parse_stylesheet(self.css.clone()))
            .fonts(fonts)
            .node(node)
            .build())
    }

    /// Always draws at a device pixel ratio of 1, like upstream.
    fn svg<'f>(&self, node: Node, images: Images, fonts: &'f Fonts) -> Result<SvgOptions<'f>, Error> {
        Ok(SvgOptions::builder()
            .viewport(self.viewport())
            .time_ms(self.time_ms.max(0) as u64)
            .font_families(self.font_families.clone().map(FontFamily::from_names))
            .lang(self.lang()?)
            .images(images)
            .grapheme_images(self.grapheme_images.clone())
            .stylesheet(Cache::shared().parse_stylesheet(self.css.clone()))
            .fonts(fonts)
            .node(node)
            .build())
    }

    /// 75 by default.
    fn quality(&self) -> Quality {
        self.quality.map(Quality::new).unwrap_or_default()
    }

    /// WebP is lossless when asked to, or when there is no quality.
    fn webp_lossless(&self) -> bool {
        self.lossless.unwrap_or(self.quality.is_none())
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

/// Decodes the images a render looks up by `src`.
///
/// # Safety
///
/// - Every pointer in `images` must be valid.
unsafe fn decode_images(images: &[ImageResource]) -> Result<Images, Error> {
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
    Ok(sources)
}

fn render_request(request: &str, images: Images) -> Result<Vec<u8>, Error> {
    let Request { output, scenes, options } = serde_json::from_str(request)?;
    // A cheap snapshot, so a font can load while this renders.
    let fonts = GLOBAL_FONTS.read().unwrap().clone();
    let first = || -> Result<Node, Error> {
        let scene = scenes.first().ok_or("Expected a node")?;
        Ok(serde_json::from_str(scene.node.get())?)
    };

    let image = |format| -> Result<Vec<u8>, Error> {
        let image = takumi::render(options.raster(first()?, images.clone(), &fonts)?)?;
        let mut bytes = Vec::new();
        takumi::write_image(&image, &mut bytes, format)?;
        Ok(bytes)
    };
    let animation = |format| -> Result<Vec<u8>, Error> {
        if scenes.is_empty() {
            return Err("Expected at least one animation scene".into());
        }
        if options.fps == 0 {
            return Err("Expected fps to be greater than 0".into());
        }
        let scenes = scenes
            .iter()
            .map(|scene| {
                let node = serde_json::from_str(scene.node.get())?;
                Ok(SequentialScene::builder()
                    .duration_ms(scene.duration_ms)
                    .options(options.raster(node, images.clone(), &fonts)?)
                    .build())
            })
            .collect::<Result<Vec<_>, Error>>()?;
        let mut bytes = Vec::new();
        takumi::write_animation(&scenes, options.fps, format, &mut bytes)?;
        Ok(bytes)
    };

    match output {
        Output::Png => image(OutputFormat::Png),
        Output::Jpeg => image(OutputFormat::Jpeg { quality: options.quality() }),
        Output::Webp if options.webp_lossless() => image(OutputFormat::WebPLossless),
        Output::Webp => image(OutputFormat::WebP { quality: options.quality() }),
        Output::Ico => image(OutputFormat::Ico),
        Output::Svg => Ok(takumi::render_svg(options.svg(first()?, images.clone(), &fonts)?)?.into_bytes()),
        Output::Layout => Ok(serde_json::to_vec(&takumi::measure(options.raster(first()?, images.clone(), &fonts)?)?)?),
        Output::Needs => {
            let needs = takumi::needs(options.raster(first()?, images.clone(), &fonts)?);
            Ok(serde_json::to_vec(&serde_json::json!({
                "images": needs.images,
                "missingCharacters": needs.missing_characters,
                "fallbacks": needs.fallbacks,
                "unresolvedFamilies": needs.unresolved_families,
                "ignoredDeclarations": needs.ignored_declarations,
            }))?)
        }
        Output::AnimatedWebp => animation(AnimationFormat::WebP(
            AnimatedWebpOptions::builder()
                .lossless(options.webp_lossless())
                .quality(options.quality.unwrap_or(75))
                .build(),
        )),
        Output::Apng => animation(AnimationFormat::Apng(AnimatedPngOptions::default())),
        Output::Gif => animation(AnimationFormat::Gif(AnimatedGifOptions::default())),
    }
}

/// What a font registers as, in place of what its file says.
#[derive(Deserialize)]
struct FontOptions {
    name: Option<String>,
    weight: Option<f32>,
    style: Option<String>,
}

fn register_font(data: &[u8], options: &str) -> Result<Vec<u8>, Error> {
    let FontOptions { name, weight, style } = serde_json::from_str(options)?;
    let style = style
        .map(|style| FontStyle::from_css_str(&style).map_err(|e| format!("Invalid font style '{style}': {e}")))
        .transpose()?;
    let font = FontResource::new(data).override_info(FontOverride {
        family_name: name.map(Into::into),
        weight,
        style,
        ..Default::default()
    });
    // Decompressed before the lock, so a large font does not stall renders.
    let font = font.into_resolved()?;

    let families = GLOBAL_FONTS.write().unwrap().register(font)?;
    // takumi accepts a truncated font but finds no faces in it.
    if families.is_empty() {
        return Err("The font has no usable faces".into());
    }
    Ok(serde_json::to_vec(&families)?)
}

/// Hands a result to the caller, who releases it with `free_buffer`. Null on failure, see `get_last_error`.
///
/// # Safety
///
/// - `out_len` must be a valid pointer.
unsafe fn into_buffer(result: Result<Vec<u8>, Error>, out_len: *mut usize) -> *mut u8 {
    match result {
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

/// Registers a font for every later render. Returns its families as JSON, or null on failure, see `get_last_error`.
///
/// # Safety
///
/// - `data` must point to `len` bytes, it may be null when `len` is 0.
/// - `options` must be a valid null-terminated C string pointer.
/// - `out_len` must be a valid pointer, it receives the length of the returned buffer.
/// - The returned buffer must be released with `free_buffer`.
#[no_mangle]
pub unsafe extern "C" fn load_font(
    data: *const u8,
    len: usize,
    options: *const std::ffi::c_char,
    out_len: *mut usize,
) -> *mut u8 {
    let data = if len == 0 { &[] } else { unsafe { std::slice::from_raw_parts(data, len) } };
    let result = || register_font(data, unsafe { CStr::from_ptr(options) }.to_str()?);
    unsafe { into_buffer(result(), out_len) }
}

/// Removes every face of a font family. Returns whether it had any.
///
/// # Safety
///
/// - `family` must be a valid null-terminated C string pointer.
#[no_mangle]
pub unsafe extern "C" fn unregister_font(family: *const std::ffi::c_char) -> bool {
    let family = unsafe { CStr::from_ptr(family) }.to_string_lossy();
    GLOBAL_FONTS.write().unwrap().unregister_family(&family)
}

/// Removes every loaded font, which leaves the embedded one.
#[no_mangle]
pub extern "C" fn clear_fonts() {
    *GLOBAL_FONTS.write().unwrap() = embedded_fonts();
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

/// Renders a JSON request. Returns null on failure, see `get_last_error`.
///
/// # Safety
///
/// - `request` must be a valid null-terminated C string pointer.
/// - `images` must point to `images_len` valid entries, it may be null when `images_len` is 0.
/// - `out_len` must be a valid pointer, it receives the length of the returned buffer.
/// - The returned buffer must be released with `free_buffer`.
#[no_mangle]
pub unsafe extern "C" fn render(
    request: *const std::ffi::c_char,
    images: *const ImageResource,
    images_len: usize,
    out_len: *mut usize,
) -> *mut u8 {
    let images = if images_len == 0 {
        &[]
    } else {
        unsafe { std::slice::from_raw_parts(images, images_len) }
    };
    let result = || render_request(unsafe { CStr::from_ptr(request) }.to_str()?, unsafe { decode_images(images) }?);
    unsafe { into_buffer(result(), out_len) }
}

/// Releases a buffer returned by `render` or `load_font`.
///
/// # Safety
///
/// - `data` and `len` must come from a single call, and be freed only once.
#[no_mangle]
pub unsafe extern "C" fn free_buffer(data: *mut u8, len: usize) {
    drop(unsafe { Box::from_raw(std::ptr::slice_from_raw_parts_mut(data, len)) });
}

#[cfg(test)]
mod tests {
    use super::*;

    const SVG: &[u8] = b"<svg xmlns='http://www.w3.org/2000/svg' width='64' height='64'><circle cx='32' cy='32' r='30' fill='red'/></svg>";
    const IMAGE: &str = r#"{"type":"image","src":"a.svg","width":64,"height":64}"#;

    fn render(output: &str, node: &str, options: &str, data: Option<&[u8]>) -> Result<Vec<u8>, String> {
        let request = format!(
            r#"{{"output":"{output}","scenes":[{{"node":{node},"durationMs":0}}],"options":{{"width":64,"height":64,"fontSize":16,"devicePixelRatio":1{options}}}}}"#
        );
        let images: Vec<_> = data
            .map(|data| ImageResource { src: c"a.svg".as_ptr(), data: data.as_ptr(), len: data.len() })
            .into_iter()
            .collect();
        unsafe { decode_images(&images) }
            .and_then(|images| render_request(&request, images))
            .map_err(|e| e.to_string())
    }

    #[test]
    fn draws_images_by_src() {
        assert_ne!(render("png", IMAGE, "", Some(SVG)), render("png", IMAGE, "", None));
        assert!(render("png", IMAGE, "", Some(b"junk")).unwrap_err().contains("a.svg"));
        assert!(render("png", IMAGE, "", Some(b"")).is_err());
    }

    #[test]
    fn quality_picks_the_encoder() {
        let size = |output, options| render(output, IMAGE, options, Some(SVG)).unwrap().len();
        assert!(size("jpeg", r#","quality":1"#) < size("jpeg", r#","quality":100"#));
        assert_eq!(size("jpeg", ""), size("jpeg", r#","quality":75"#));
        assert_eq!(size("webp", ""), size("webp", r#","quality":1,"lossless":true"#));
        assert_ne!(size("webp", ""), size("webp", r#","quality":1"#));
    }

    #[test]
    fn draws_text_without_a_loaded_font() {
        let text = |text| render("png", &format!(r#"{{"type":"text","text":"{text}"}}"#), "", None).unwrap();
        assert_ne!(text("Hello"), text(""));
    }
}
