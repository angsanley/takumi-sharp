using System.Text.Json;
using TakumiSharp.Models;

namespace TakumiSharp;

public static class Takumi
{
  public static void LoadFont(string fontPath) => Internal.Renderer.LoadFont(fontPath);
  public static void LoadFont(ReadOnlySpan<byte> fontData) => Internal.Renderer.LoadFont(fontData);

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
  {
    if (quality is < 0 or > 100)
    {
      throw new ArgumentOutOfRangeException(nameof(quality), quality, "Quality must be between 0 and 100");
    }

    string nodeJson = JsonSerializer.Serialize(node);
    return Internal.Renderer.Render(
      nodeJson,
      width: width,
      height: height,
      fontSize: fontSize,
      devicePixelRatio: devicePixelRatio,
      format: format.ToInternalImageFormat(),
      quality: quality,
      images: images
    );
  }

}
