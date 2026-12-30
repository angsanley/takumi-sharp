using TakumiSharp.Internal;
using TakumiSharp.Models;

namespace TakumiSharp;

public static class Takumi
{
  public static void LoadFont(string fontPath) => Renderer.LoadFont(fontPath);
  public static void LoadFont(ReadOnlySpan<byte> fontData) => Renderer.LoadFont(fontData);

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
    => Renderer.Measure(node, options ?? new RenderOptions());

  /// <summary>
  /// Renders scenes one after the other to an animated image.
  /// </summary>
  public static byte[] RenderAnimation(IReadOnlyList<AnimationScene> scenes, AnimationOptions options)
    => Renderer.Render(options.Format.ToOutput(), scenes, options);
}
