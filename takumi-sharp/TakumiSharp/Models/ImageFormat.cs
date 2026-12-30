namespace TakumiSharp.Models;

public enum ImageFormat
{
  // Values are pinned, callers may have stored them.
  Png = 0,
  Jpeg = 1,
  WebP = 3,
  Ico = 9
}

public enum AnimationFormat
{
  WebP,
  Apng,
  Gif
}

internal static class ImageFormatExtensions
{
  internal static string ToOutput(this ImageFormat format) => format switch
  {
    ImageFormat.Jpeg => "jpeg",
    ImageFormat.WebP => "webp",
    ImageFormat.Ico => "ico",
    _ => "png"
  };

  internal static string ToOutput(this AnimationFormat format) => format switch
  {
    AnimationFormat.Apng => "apng",
    AnimationFormat.Gif => "gif",
    _ => "animatedWebp"
  };
}
