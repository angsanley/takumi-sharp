using System.Text;
using TakumiSharp.Internal;
using TakumiSharp.Models;

namespace TakumiSharp;

/// <summary>
/// The functions of the <c>takumi</c> crate. They throw an <see cref="InvalidOperationException"/> where the crate returns an error.
/// </summary>
public static class Takumi
{
  /// <summary>Draws one frame. <see cref="WriteImage"/> encodes it.</summary>
  public static unsafe Bitmap Render(RenderOptions options)
    => Native.Call("render", new { options }, (data, _) => ReadBitmap(ref data));

  /// <summary>Encodes a bitmap to <paramref name="destination"/>.</summary>
  public static void WriteImage(Bitmap image, Stream destination, OutputFormat format)
    => destination.Write(Native.CallBytes("writeImage", new { image, format }));

  /// <summary>Lays out a node tree without drawing it.</summary>
  public static MeasuredNode Measure(RenderOptions options)
    => Native.Call<MeasuredNode>("measure", new { options });

  /// <summary>
  /// Reports what a render would leave out: missing images, characters and fonts, and ignored CSS.
  /// <see cref="Render"/> itself does not warn about these.
  /// </summary>
  public static RenderNeeds Needs(RenderOptions options)
    => Native.Call<RenderNeeds>("needs", new { options });

  /// <summary>Lists the characters that no registered font draws.</summary>
  public static IReadOnlyList<Rune> UncoveredCharacters(RenderOptions options)
    => Native.Call<List<Rune>>("uncoveredCharacters", new { options });

  /// <summary>Renders a node tree to an SVG document.</summary>
  public static string RenderSvg(SvgOptions options)
    => Encoding.UTF8.GetString(Native.CallBytes("renderSvg", new { options }));

  /// <summary>
  /// Renders every frame of the scenes, one scene after the other. <see cref="WriteAnimation"/> needs much less memory.
  /// </summary>
  public static unsafe IReadOnlyList<AnimationFrame> RenderAnimation(IReadOnlyList<SequentialScene> scenes, int fps)
    => Native.Call("renderAnimation", new { scenes, fps }, (data, length) =>
    {
      var frames = new List<AnimationFrame>();
      for (byte* end = data + length; data < end;)
      {
        int durationMs = *(int*)data;
        data += sizeof(int);
        frames.Add(new AnimationFrame(ReadBitmap(ref data), durationMs));
      }
      return frames;
    });

  /// <summary>
  /// Renders scenes, one after the other, and encodes them to <paramref name="destination"/>. Every scene must have the same size.
  /// </summary>
  public static void WriteAnimation(IReadOnlyList<SequentialScene> scenes, int fps, AnimationFormat format, Stream destination)
    => destination.Write(Native.CallBytes("writeAnimation", new { scenes, fps, format }));

  /// <summary>Encodes frames of the same size as an animated GIF.</summary>
  public static void WriteAnimatedGif(IReadOnlyList<AnimationFrame> frames, Stream destination, AnimatedGifOptions options)
    => WriteAnimatedFrames(frames, destination, AnimationFormat.Gif(options));

  /// <summary>Encodes frames of the same size as an animated PNG.</summary>
  public static void WriteAnimatedPng(IReadOnlyList<AnimationFrame> frames, Stream destination, AnimatedPngOptions options)
    => WriteAnimatedFrames(frames, destination, AnimationFormat.Apng(options));

  /// <summary>Encodes frames of the same size as an animated WebP.</summary>
  public static void WriteAnimatedWebp(IReadOnlyList<AnimationFrame> frames, Stream destination, AnimatedWebpOptions options)
    => WriteAnimatedFrames(frames, destination, AnimationFormat.WebP(options));

  static void WriteAnimatedFrames(IReadOnlyList<AnimationFrame> frames, Stream destination, AnimationFormat format)
    => destination.Write(Native.CallBytes("writeAnimatedFrames", new { frames, format }));

  /// <summary>Reads what <c>push_bitmap</c> in takumi-native writes, and moves past it.</summary>
  static unsafe Bitmap ReadBitmap(ref byte* data)
  {
    int width = *(int*)data;
    int height = *((int*)data + 1);
    var pixels = new ReadOnlySpan<byte>(data + 8, checked(width * height * 4)).ToArray();
    data += 8 + pixels.Length;
    return new Bitmap(width, height, pixels);
  }
}
