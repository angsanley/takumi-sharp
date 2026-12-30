using TakumiSharp.Internal;
using TakumiSharp.Models;

namespace TakumiSharp;

public static class Takumi
{
  /// <summary>
  /// Loads a font file for every later render.
  /// </summary>
  /// <returns>The families in the file, whose names <c>FontFamily</c> and <see cref="UnregisterFont"/> take.</returns>
  public static IReadOnlyList<RegisteredFamily> LoadFont(string fontPath, FontOptions? options = null)
    => File.Exists(fontPath)
      ? Renderer.LoadFont(File.ReadAllBytes(fontPath), options)
      : throw new FileNotFoundException("Font file not found", fontPath);

  /// <inheritdoc cref="LoadFont(string, FontOptions?)"/>
  public static IReadOnlyList<RegisteredFamily> LoadFont(ReadOnlySpan<byte> fontData, FontOptions? options = null)
    => Renderer.LoadFont(fontData, options);

  /// <summary>
  /// Removes a loaded font family.
  /// </summary>
  /// <returns>Whether the family was loaded.</returns>
  public static bool UnregisterFont(string family) => Renderer.UnregisterFont(family);

  /// <summary>
  /// Removes every loaded font, which leaves the built-in Geist.
  /// </summary>
  public static void ClearFonts() => Bindings.NativeBindings.clear_fonts();

  /// <summary>
  /// Renders a node tree to an encoded image.
  /// </summary>
  /// <param name="quality">0 to 100 for JPEG and WebP, ignored by other formats. By default JPEG uses 75 and WebP is lossless.</param>
  /// <param name="images">Encoded image bytes keyed by the <c>Src</c> or CSS <c>url()</c> that references them. Takumi never reads files or URLs itself.</param>
  public static byte[] Render(
    NodeKind node,
    int? width = null,
    int? height = null,
    float fontSize = 16f,
    float devicePixelRatio = 1f,
    ImageFormat format = ImageFormat.WebP,
    int? quality = null,
    IReadOnlyDictionary<string, byte[]>? images = null)
    => Render(node, new RenderOptions
    {
      Width = width,
      Height = height,
      FontSize = fontSize,
      DevicePixelRatio = devicePixelRatio,
      Format = format,
      Quality = quality,
      Images = images
    });

  /// <summary>
  /// Renders a node tree to an encoded image.
  /// </summary>
  public static byte[] Render(NodeKind node, RenderOptions options)
    => Renderer.Render(options.Format.ToOutput(), [new AnimationScene(node, 0)], options);

  /// <summary>
  /// Renders a node tree to an SVG document. Ignores the options that only apply to pixels:
  /// format, quality, device pixel ratio, dithering and debug borders.
  /// </summary>
  public static string RenderSvg(NodeKind node, RenderOptions? options = null)
    => System.Text.Encoding.UTF8.GetString(Renderer.Render("svg", [new AnimationScene(node, 0)], options ?? new RenderOptions()));

  /// <summary>
  /// Lays out a node tree without drawing it.
  /// </summary>
  public static MeasuredNode Measure(NodeKind node, RenderOptions? options = null)
    => Renderer.RenderJson<MeasuredNode>("layout", node, options);

  /// <summary>
  /// Reports what a render would leave out: missing images, characters and fonts, and ignored CSS.
  /// <see cref="Render(NodeKind, RenderOptions)"/> itself does not warn about these.
  /// </summary>
  public static RenderNeeds Needs(NodeKind node, RenderOptions? options = null)
    => Renderer.RenderJson<RenderNeeds>("needs", node, options);

  /// <summary>
  /// Renders scenes one after the other to an animated image.
  /// </summary>
  public static byte[] RenderAnimation(IReadOnlyList<AnimationScene> scenes, AnimationOptions options)
    => Renderer.Render(options.Format.ToOutput(), scenes, options);
}
