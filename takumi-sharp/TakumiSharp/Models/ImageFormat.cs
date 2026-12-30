using TakumiSharp.Bindings;

namespace TakumiSharp.Models;

public enum ImageFormat
{
  // Values are pinned, callers may have stored them.
  Png = 0,
  Jpeg = 1,
  WebP = 3,
  Ico = 9
}

internal static class ImageFormatExtensions
{
  internal static Bindings.ImageFormat ToInternalImageFormat(this ImageFormat format) => format switch
  {
    ImageFormat.Png => Bindings.ImageFormat.Png,
    ImageFormat.Jpeg => Bindings.ImageFormat.Jpeg,
    ImageFormat.WebP => Bindings.ImageFormat.WebP,
    ImageFormat.Ico => Bindings.ImageFormat.Ico,
    _ => Bindings.ImageFormat.Png
  };
}