//! The C ABI that TakumiSharp calls. Each request is JSON that names one item of the `takumi` crate.

use std::{
    borrow::Cow,
    collections::{BTreeMap, BTreeSet, HashMap},
    ffi::c_void,
    sync::{Arc, RwLock},
};

use serde::{Deserialize, Serialize};
use serde_json::value::RawValue;
use takumi::prelude::{
    AnimatedGifOptions, AnimatedPngOptions, AnimatedWebpOptions, AnimationFormat, AnimationFrame,
    Bitmap, Cache, CacheOptions, ColorScheme, DitheringAlgorithm, FontFamily, FontOverride,
    FontResource, FontSource, FontStyle, Fonts, FromCssStr, GraphemeImages, ImageCacheMode,
    ImageSource, ImageSourceInput, Lang, Node, NodeKind, OutputFormat, Quality, RenderOptions, RgbaImage,
    SequentialScene, StyleSheet, SvgOptions, UnicodeRange, Viewport,
};

type Error = Box<dyn std::error::Error>;

/// A value that C# holds a pointer to.
enum Object {
    Fonts(RwLock<Fonts>),
    Cache(Cache),
    Image(ImageSource),
    Rgba(RgbaImage),
    StyleSheet(Arc<StyleSheet>),
}

// Any thread can use or free an object.
const _: () = {
    const fn shared<T: Send + Sync>() {}
    shared::<Object>()
};

/// The position of a pointer in a call's objects.
type ObjectIndex = usize;
/// The position of some bytes in a call's blobs.
type BlobIndex = usize;

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", rename_all_fields = "camelCase")]
enum Request<'a> {
    FontsDefault,
    FontsWithSystemFonts { fonts: Vec<FontInput> },
    FontsRegister { fonts: ObjectIndex, font: FontInput },
    FontsUnregisterFamily { fonts: ObjectIndex, family: String },
    FontsLoadFontFile { fonts: ObjectIndex, url: String, source: BlobIndex },
    CacheShared,
    CacheNew { max_bytes: u64, images: CacheMode, glyphs: CacheMode, fonts: CacheMode },
    CacheStats { cache: ObjectIndex },
    CacheDecodeImage { cache: ObjectIndex, bytes: BlobIndex, mode: CacheMode },
    CacheParseStylesheet { cache: ObjectIndex, sources: Vec<String> },
    ImageSourceFromBytes { bytes: BlobIndex },
    ImageSourceDimensions { image: ObjectIndex },
    RgbaImageNew { data: BlobIndex, width: u32, height: u32, premultiplied: bool },
    StyleSheetParseList { sources: Vec<String> },
    StyleSheetParseListLoosy { sources: Vec<String> },
    NodeImageUrls {
        #[serde(borrow)]
        node: &'a RawValue,
    },
    Render {
        #[serde(borrow)]
        options: Options<'a>,
    },
    WriteImage { image: BitmapInput, format: FormatInput },
    Measure {
        #[serde(borrow)]
        options: Options<'a>,
    },
    Needs {
        #[serde(borrow)]
        options: Options<'a>,
    },
    UncoveredCharacters {
        #[serde(borrow)]
        options: Options<'a>,
    },
    RenderSvg {
        #[serde(borrow)]
        options: Options<'a>,
    },
    RenderAnimation {
        #[serde(borrow)]
        scenes: Vec<SceneInput<'a>>,
        fps: u32,
    },
    WriteAnimation {
        #[serde(borrow)]
        scenes: Vec<SceneInput<'a>>,
        fps: u32,
        format: AnimationFormatInput,
    },
    WriteAnimatedFrames { frames: Vec<FrameInput>, format: AnimationFormatInput },
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
enum CacheMode {
    Auto,
    None,
}

impl From<CacheMode> for ImageCacheMode {
    fn from(mode: CacheMode) -> Self {
        match mode {
            CacheMode::Auto => Self::Auto,
            CacheMode::None => Self::None,
        }
    }
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct FontInput {
    source: BlobIndex,
    #[serde(default)]
    info_override: OverrideInput,
    generic_family: Option<String>,
    #[serde(default)]
    unicode_range: Vec<RangeInput>,
}

#[derive(Default, Deserialize)]
#[serde(rename_all = "camelCase")]
struct OverrideInput {
    family_name: Option<String>,
    weight: Option<f32>,
    style: Option<String>,
    width: Option<f32>,
    #[serde(default)]
    axes: BTreeMap<String, f32>,
}

#[derive(Deserialize)]
struct RangeInput {
    from: u32,
    to: u32,
}

impl FontInput {
    fn resource<'a>(self, inputs: &Inputs<'a>) -> Result<FontResource<'a>, Error> {
        let info = self.info_override;
        let style = info
            .style
            .map(|style| FontStyle::from_css_str(&style).map_err(|e| format!("Invalid font style '{style}': {e}")))
            .transpose()?;
        let mut font = FontResource::new(inputs.blob(self.source)?).override_info(FontOverride {
            family_name: info.family_name.map(Into::into),
            weight: info.weight,
            style,
            width: info.width,
            axes: info.axes.into_iter().collect(),
        });
        if !self.unicode_range.is_empty() {
            font = font.unicode_range(self.unicode_range.iter().map(|r| UnicodeRange::new(r.from, r.to)).collect());
        }
        Ok(match self.generic_family {
            Some(keyword) => font.generic_family(keyword.parse()?),
            None => font,
        })
    }
}

/// `RenderOptions` or `SvgOptions`.
#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct Options<'a> {
    viewport: ViewportInput,
    fonts: ObjectIndex,
    /// Parsed on its own, so the request around it does not use up serde_json's nesting limit.
    #[serde(borrow)]
    node: &'a RawValue,
    #[serde(default)]
    images: HashMap<Arc<str>, ObjectIndex>,
    #[serde(default)]
    grapheme_images: GraphemeImages,
    cache: Option<ObjectIndex>,
    stylesheet: Option<ObjectIndex>,
    time_ms: u64,
    font_families: Option<Vec<String>>,
    lang: Option<Lang>,
    #[serde(default)]
    draw_debug_border: bool,
    #[serde(default)]
    dithering: DitheringAlgorithm,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct ViewportInput {
    size: SizeInput,
    font_size: f32,
    device_pixel_ratio: f32,
    color_scheme: ColorScheme,
}

#[derive(Deserialize)]
struct SizeInput {
    width: Option<u32>,
    height: Option<u32>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct SceneInput<'a> {
    #[serde(borrow)]
    options: Options<'a>,
    duration_ms: u32,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
struct FrameInput {
    image: BitmapInput,
    duration_ms: u32,
}

#[derive(Deserialize)]
struct BitmapInput {
    width: u32,
    height: u32,
    data: BlobIndex,
}

#[derive(Deserialize)]
#[serde(tag = "type", rename_all = "camelCase")]
enum FormatInput {
    Png,
    Jpeg { quality: u8 },
    WebP { quality: u8 },
    WebPLossless,
    Ico,
}

#[derive(Deserialize)]
#[serde(tag = "type", content = "options", rename_all = "camelCase", rename_all_fields = "camelCase")]
enum AnimationFormatInput {
    WebP {
        blend: bool,
        dispose: bool,
        loop_count: Option<u16>,
        lossless: bool,
        quality: u8,
        speed: Option<u8>,
    },
    Apng { loop_count: Option<u16> },
    Gif { loop_count: Option<u16> },
}

impl From<FormatInput> for OutputFormat {
    fn from(format: FormatInput) -> Self {
        match format {
            FormatInput::Png => Self::Png,
            FormatInput::Jpeg { quality } => Self::Jpeg { quality: Quality::new(quality) },
            FormatInput::WebP { quality } => Self::WebP { quality: Quality::new(quality) },
            FormatInput::WebPLossless => Self::WebPLossless,
            FormatInput::Ico => Self::Ico,
        }
    }
}

impl From<AnimationFormatInput> for AnimationFormat {
    fn from(format: AnimationFormatInput) -> Self {
        match format {
            AnimationFormatInput::WebP { blend, dispose, loop_count, lossless, quality, speed } => Self::WebP(
                AnimatedWebpOptions::builder()
                    .blend(blend)
                    .dispose(dispose)
                    .loop_count(loop_count)
                    .lossless(lossless)
                    .quality(quality)
                    .speed(speed)
                    .build(),
            ),
            AnimationFormatInput::Apng { loop_count } => {
                Self::Apng(AnimatedPngOptions::builder().loop_count(loop_count).build())
            }
            AnimationFormatInput::Gif { loop_count } => {
                Self::Gif(AnimatedGifOptions::builder().loop_count(loop_count).build())
            }
        }
    }
}

/// What a request works with besides its JSON.
struct Inputs<'a> {
    blobs: Vec<&'a [u8]>,
    objects: Vec<&'a Object>,
}

impl<'a> Inputs<'a> {
    fn blob(&self, index: usize) -> Result<&'a [u8], Error> {
        Ok(self.blobs.get(index).ok_or("A blob is missing")?)
    }

    fn fonts(&self, index: usize) -> Result<&'a RwLock<Fonts>, Error> {
        match self.objects.get(index) {
            Some(Object::Fonts(fonts)) => Ok(fonts),
            _ => Err("Expected fonts".into()),
        }
    }

    fn cache(&self, index: usize) -> Result<&'a Cache, Error> {
        match self.objects.get(index) {
            Some(Object::Cache(cache)) => Ok(cache),
            _ => Err("Expected a cache".into()),
        }
    }

    fn stylesheet(&self, index: Option<usize>) -> Result<Arc<StyleSheet>, Error> {
        match index.map(|index| self.objects.get(index)) {
            None => Ok(Arc::default()),
            Some(Some(Object::StyleSheet(sheet))) => Ok(Arc::clone(sheet)),
            _ => Err("Expected a stylesheet".into()),
        }
    }

    fn images(&self, images: &HashMap<Arc<str>, usize>) -> Result<HashMap<Arc<str>, ImageSource>, Error> {
        images
            .iter()
            .map(|(src, index)| match self.objects.get(*index) {
                Some(Object::Image(image)) => Ok((Arc::clone(src), image.clone())),
                _ => Err("Expected an image".into()),
            })
            .collect()
    }

    fn bitmap(&self, image: &BitmapInput) -> Result<Bitmap, Error> {
        let data = self.blob(image.data)?.to_vec();
        Ok(Bitmap::from_raw(image.width, image.height, data).ok_or("The pixels do not match the size of the bitmap")?)
    }

    fn node(&self, json: &RawValue) -> Result<Node, Error> {
        let mut node = serde_json::from_str(json.get())?;
        self.attach_sources(&mut node)?;
        Ok(node)
    }

    /// Replaces each `src` that stands for bytes or an object, which C# writes as `\0blob:<index>` or `\0object:<index>`.
    fn attach_sources(&self, node: &mut Node) -> Result<(), Error> {
        match &mut node.kind {
            NodeKind::Container { children } => children.iter_mut().try_for_each(|child| self.attach_sources(child)),
            NodeKind::Image(image) => {
                let ImageSourceInput::Url(url) = &image.src else { return Ok(()) };
                if let Some(index) = url.strip_prefix("\0blob:") {
                    image.src = ImageSourceInput::Buffer(self.blob(index.parse()?)?.to_vec());
                } else if let Some(index) = url.strip_prefix("\0object:") {
                    image.src = match self.objects.get(index.parse::<ObjectIndex>()?) {
                        Some(Object::Image(source)) => ImageSourceInput::Loaded(source.clone()),
                        Some(Object::Rgba(pixels)) => ImageSourceInput::Rgba(pixels.clone()),
                        _ => return Err("Expected an image".into()),
                    };
                }
                Ok(())
            }
            _ => Ok(()),
        }
    }

    /// A cheap snapshot, so a font can register while this renders.
    fn snapshot(&self, options: &Options) -> Result<Fonts, Error> {
        Ok(self.fonts(options.fonts)?.read().unwrap().clone())
    }

    fn raster<'f>(&self, options: &Options, fonts: &'f Fonts) -> Result<RenderOptions<'f>, Error> {
        let builder = RenderOptions::builder()
            .viewport(options.viewport())
            .fonts(fonts)
            .node(self.node(options.node)?)
            .draw_debug_border(options.draw_debug_border)
            .images(self.images(&options.images)?)
            .grapheme_images(options.grapheme_images.clone())
            .stylesheet(self.stylesheet(options.stylesheet)?)
            .time_ms(options.time_ms)
            .dithering(options.dithering)
            .font_families(options.families())
            .lang(options.lang);
        Ok(match options.cache {
            Some(cache) => builder.cache(self.cache(cache)?.clone()).build(),
            None => builder.build(),
        })
    }

    fn svg<'f>(&self, options: &Options, fonts: &'f Fonts) -> Result<SvgOptions<'f>, Error> {
        Ok(SvgOptions::builder()
            .viewport(options.viewport())
            .fonts(fonts)
            .node(self.node(options.node)?)
            .images(self.images(&options.images)?)
            .grapheme_images(options.grapheme_images.clone())
            .cache(options.cache.map_or_else(|| Ok(Cache::shared()), |cache| self.cache(cache).cloned())?)
            .stylesheet(self.stylesheet(options.stylesheet)?)
            .time_ms(options.time_ms)
            .font_families(options.families())
            .lang(options.lang)
            .build())
    }

    fn scenes<'f>(&self, scenes: &[SceneInput], fonts: &'f [Fonts]) -> Result<Vec<SequentialScene<'f>>, Error> {
        scenes
            .iter()
            .zip(fonts)
            .map(|(scene, fonts)| {
                Ok(SequentialScene::builder()
                    .options(self.raster(&scene.options, fonts)?)
                    .duration_ms(scene.duration_ms)
                    .build())
            })
            .collect()
    }

    fn scene_fonts(&self, scenes: &[SceneInput]) -> Result<Vec<Fonts>, Error> {
        scenes.iter().map(|scene| self.snapshot(&scene.options)).collect()
    }
}

impl Options<'_> {
    fn viewport(&self) -> Viewport {
        Viewport::new((self.viewport.size.width, self.viewport.size.height))
            .with_font_size(self.viewport.font_size)
            .with_device_pixel_ratio(self.viewport.device_pixel_ratio)
            .with_color_scheme(self.viewport.color_scheme)
    }

    fn families(&self) -> Option<FontFamily> {
        self.font_families.clone().map(FontFamily::from_names)
    }
}

/// `Fonts::default()` with the font that the Node package embeds, which draws text no registered font covers.
fn default_fonts() -> Result<Fonts, Error> {
    let geist = FontSource::from_static(include_bytes!("../assets/geist-latin-wght-300-800.ttf"));
    let geist = FontResource::new(geist).override_info(FontOverride {
        family_name: Some("Geist".into()),
        ..Default::default()
    });
    Ok(Fonts::with_system_fonts([geist])?)
}

/// `RenderNeeds`, which has no JSON form of its own. The last two hold types that takumi does not export.
#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct NeedsOutput<F: Serialize, D: Serialize> {
    images: BTreeSet<String>,
    font_files: BTreeSet<String>,
    loaded_font_files: BTreeSet<String>,
    missing_characters: Vec<char>,
    unresolved_families: Vec<String>,
    fallbacks: F,
    ignored_declarations: D,
}

enum Reply {
    Bytes(Vec<u8>),
    Object(Object),
}

fn json(value: impl Serialize) -> Result<Reply, Error> {
    Ok(Reply::Bytes(serde_json::to_vec(&value)?))
}

fn fonts(fonts: Fonts) -> Reply {
    Reply::Object(Object::Fonts(RwLock::new(fonts)))
}

/// The width and height, then the RGBA pixels.
fn push_bitmap(bytes: &mut Vec<u8>, image: &Bitmap) {
    bytes.reserve(8 + image.as_raw().len());
    bytes.extend(image.width().to_le_bytes());
    bytes.extend(image.height().to_le_bytes());
    bytes.extend(image.as_raw());
}

fn handle(request: &[u8], inputs: &Inputs) -> Result<Reply, Error> {
    let mut bytes = Vec::new();
    match serde_json::from_slice(request)? {
        Request::FontsDefault => return Ok(fonts(default_fonts()?)),
        Request::FontsWithSystemFonts { fonts: system } => {
            let system = system.into_iter().map(|font| font.resource(inputs)).collect::<Result<Vec<_>, _>>()?;
            return Ok(fonts(Fonts::with_system_fonts(system)?));
        }
        Request::FontsRegister { fonts, font } => {
            // Decompressed before the lock, so a large font does not stall renders.
            let font = font.resource(inputs)?.into_resolved()?;
            let families = inputs.fonts(fonts)?.write().unwrap().register(font)?;
            // takumi accepts a truncated font but finds no faces in it.
            if families.is_empty() {
                return Err("The font has no usable faces".into());
            }
            return json(families);
        }
        Request::FontsUnregisterFamily { fonts, family } => {
            return json(inputs.fonts(fonts)?.write().unwrap().unregister_family(&family));
        }
        Request::FontsLoadFontFile { fonts, url, source } => {
            let source = FontSource::from(inputs.blob(source)?).into_decoded()?.0;
            inputs.fonts(fonts)?.write().unwrap().load_font_file(url, source)?;
        }
        Request::CacheShared => return Ok(Reply::Object(Object::Cache(Cache::shared()))),
        Request::CacheNew { max_bytes, images, glyphs, fonts } => {
            let cache = CacheOptions::builder().max_bytes(max_bytes).images(images.into()).glyphs(glyphs.into()).fonts(fonts.into());
            return Ok(Reply::Object(Object::Cache(cache.build())));
        }
        Request::CacheStats { cache } => {
            let stats = inputs.cache(cache)?.stats();
            let kind = |kind: takumi::prelude::CacheKindStats| {
                serde_json::json!({ "current": kind.current, "hits": kind.hits, "misses": kind.misses, "evictions": kind.evictions })
            };
            return json(serde_json::json!({
                "memory": { "current": stats.memory.current, "high": stats.memory.high },
                "images": kind(stats.images),
                "glyphs": kind(stats.glyphs),
                "fonts": kind(stats.fonts),
            }));
        }
        Request::CacheDecodeImage { cache, bytes, mode } => {
            let image = inputs.cache(cache)?.decode_image(inputs.blob(bytes)?, mode.into())?;
            return Ok(Reply::Object(Object::Image(image)));
        }
        Request::CacheParseStylesheet { cache, sources } => {
            return Ok(Reply::Object(Object::StyleSheet(inputs.cache(cache)?.parse_stylesheet(sources))));
        }
        Request::ImageSourceFromBytes { bytes } => {
            return Ok(Reply::Object(Object::Image(ImageSource::from_bytes(inputs.blob(bytes)?)?)));
        }
        Request::ImageSourceDimensions { image } => match inputs.objects.get(image) {
            Some(Object::Image(image)) => {
                let (width, height) = image.dimensions();
                return json([width, height]);
            }
            _ => return Err("Expected an image".into()),
        },
        Request::RgbaImageNew { data, width, height, premultiplied } => {
            let pixels = RgbaImage::new(inputs.blob(data)?.to_vec(), width, height, premultiplied)?;
            return Ok(Reply::Object(Object::Rgba(pixels)));
        }
        Request::StyleSheetParseList { sources } => {
            let sheet = StyleSheet::parse_list(sources).map_err(|e| e.to_string())?;
            return Ok(Reply::Object(Object::StyleSheet(Arc::new(sheet))));
        }
        Request::StyleSheetParseListLoosy { sources } => {
            return Ok(Reply::Object(Object::StyleSheet(Arc::new(StyleSheet::parse_list_loosy(sources)))));
        }
        Request::NodeImageUrls { node } => {
            return json(inputs.node(node)?.image_urls().collect::<Vec<_>>());
        }
        Request::Render { options } => {
            push_bitmap(&mut bytes, &takumi::render(inputs.raster(&options, &inputs.snapshot(&options)?)?)?);
        }
        Request::WriteImage { image, format } => {
            takumi::write_image(&inputs.bitmap(&image)?, &mut bytes, format.into())?;
        }
        Request::Measure { options } => {
            return json(takumi::measure(inputs.raster(&options, &inputs.snapshot(&options)?)?)?);
        }
        Request::Needs { options } => {
            let needs = takumi::needs(inputs.raster(&options, &inputs.snapshot(&options)?)?);
            return json(NeedsOutput {
                images: needs.images,
                font_files: needs.font_files,
                loaded_font_files: needs.loaded_font_files,
                missing_characters: needs.missing_characters,
                fallbacks: needs.fallbacks,
                unresolved_families: needs.unresolved_families,
                ignored_declarations: needs.ignored_declarations,
            });
        }
        Request::UncoveredCharacters { options } => {
            return json(takumi::uncovered_characters(inputs.raster(&options, &inputs.snapshot(&options)?)?)?);
        }
        Request::RenderSvg { options } => {
            bytes = takumi::render_svg(inputs.svg(&options, &inputs.snapshot(&options)?)?)?.into_bytes();
        }
        Request::RenderAnimation { scenes, fps } => {
            let fonts = inputs.scene_fonts(&scenes)?;
            for frame in takumi::render_animation(&inputs.scenes(&scenes, &fonts)?, fps)? {
                bytes.extend(frame.duration_ms.to_le_bytes());
                push_bitmap(&mut bytes, &frame.image);
            }
        }
        Request::WriteAnimation { scenes, fps, format } => {
            let fonts = inputs.scene_fonts(&scenes)?;
            takumi::write_animation(&inputs.scenes(&scenes, &fonts)?, fps, format.into(), &mut bytes)?;
        }
        Request::WriteAnimatedFrames { frames, format } => {
            let frames = frames
                .iter()
                .map(|frame| Ok(AnimationFrame::new(inputs.bitmap(&frame.image)?, frame.duration_ms)))
                .collect::<Result<Vec<_>, Error>>()?;
            match format.into() {
                AnimationFormat::WebP(options) => takumi::write_animated_webp(Cow::Owned(frames), &mut bytes, options)?,
                AnimationFormat::Apng(options) => takumi::write_animated_png(&frames, &mut bytes, options)?,
                AnimationFormat::Gif(options) => takumi::write_animated_gif(Cow::Owned(frames), &mut bytes, options)?,
                _ => return Err("Unknown animation format".into()),
            }
        }
    }
    Ok(Reply::Bytes(bytes))
}

/// Borrowed bytes. `data` may be null when `len` is 0.
#[repr(C)]
#[derive(Clone, Copy)]
pub struct Blob {
    pub data: *const u8,
    pub len: usize,
}

impl Blob {
    unsafe fn as_slice<'a>(self) -> &'a [u8] {
        if self.len == 0 {
            &[]
        } else {
            unsafe { std::slice::from_raw_parts(self.data, self.len) }
        }
    }
}

/// The result of `call`.
#[repr(C)]
pub struct CallResult {
    /// The error message in UTF-8 when `is_error` is 1, else the bytes the request returns. Release it with `free_buffer`.
    pub data: *mut u8,
    pub len: usize,
    /// The object the request made, or null. Release it with `free_object`.
    pub object: *mut c_void,
    /// 1 or 0, because .NET cannot return a struct that holds a bool.
    pub is_error: u8,
}

/// Runs one JSON request.
///
/// # Safety
///
/// - `request`, and the `blobs_len` blobs at `blobs`, must be valid for the duration of this call.
/// - The `objects_len` pointers at `objects` must come from `call`, and not be freed before it returns.
/// - `blobs` and `objects` may be null when their length is 0.
#[no_mangle]
pub unsafe extern "C" fn call(
    request: Blob,
    blobs: *const Blob,
    blobs_len: usize,
    objects: *const *mut c_void,
    objects_len: usize,
) -> CallResult {
    let inputs = Inputs {
        blobs: (0..blobs_len).map(|index| unsafe { (*blobs.add(index)).as_slice() }).collect(),
        objects: (0..objects_len).map(|index| unsafe { &*(*objects.add(index)).cast::<Object>() }).collect(),
    };
    let (bytes, object, is_error) = match handle(unsafe { request.as_slice() }, &inputs) {
        Ok(Reply::Bytes(bytes)) => (bytes, std::ptr::null_mut(), 0),
        Ok(Reply::Object(object)) => (Vec::new(), Box::into_raw(Box::new(object)).cast(), 0),
        Err(error) => (error.to_string().into_bytes(), std::ptr::null_mut(), 1),
    };
    let bytes = bytes.into_boxed_slice();
    CallResult { len: bytes.len(), data: Box::into_raw(bytes).cast(), object, is_error }
}

/// Releases the bytes of a `CallResult`.
///
/// # Safety
///
/// - `data` and `len` must come from one `CallResult`, and be freed only once.
#[no_mangle]
pub unsafe extern "C" fn free_buffer(data: *mut u8, len: usize) {
    drop(unsafe { Box::from_raw(std::ptr::slice_from_raw_parts_mut(data, len)) });
}

/// Releases the object of a `CallResult`.
///
/// # Safety
///
/// - `object` must come from a `CallResult`, and be freed only once.
#[no_mangle]
pub unsafe extern "C" fn free_object(object: *mut c_void) {
    drop(unsafe { Box::from_raw(object.cast::<Object>()) });
}

#[cfg(test)]
mod tests {
    use super::*;

    fn run(request: &str, objects: Vec<&Object>, blobs: Vec<&[u8]>) -> Result<Reply, String> {
        handle(request.as_bytes(), &Inputs { blobs, objects }).map_err(|e| e.to_string())
    }

    fn render(fonts: &Object, text: &str) -> Vec<u8> {
        let request = format!(
            r#"{{"render":{{"options":{{"viewport":{{"size":{{"width":64,"height":32}},"fontSize":16,"devicePixelRatio":1,"colorScheme":"light"}},"fonts":0,"node":{{"type":"text","text":"{text}"}},"timeMs":0}}}}}}"#
        );
        match run(&request, vec![fonts], vec![]) {
            Ok(Reply::Bytes(bytes)) => bytes,
            Ok(_) => panic!("expected bytes"),
            Err(error) => panic!("{error}"),
        }
    }

    #[test]
    fn default_fonts_draw_text() {
        let Ok(Reply::Object(fonts)) = run(r#""fontsDefault""#, vec![], vec![]) else { panic!() };
        let drawn = render(&fonts, "Hello");
        assert_eq!(drawn.len(), 8 + 64 * 32 * 4);
        assert_ne!(drawn, render(&fonts, ""));
    }

    #[test]
    fn wrong_objects_and_missing_blobs_are_errors() {
        let cache = Object::Cache(Cache::shared());
        let unregister = r#"{"fontsUnregisterFamily":{"fonts":0,"family":"a"}}"#;
        assert!(run(unregister, vec![&cache], vec![]).is_err());
        assert!(run(unregister, vec![], vec![]).is_err());
        let from_bytes = r#"{"imageSourceFromBytes":{"bytes":0}}"#;
        assert!(run(from_bytes, vec![], vec![]).is_err());
        assert!(run(from_bytes, vec![], vec![b"junk"]).is_err());
    }
}
