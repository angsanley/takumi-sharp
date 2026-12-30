using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using TakumiSharp.Bindings;
using TakumiSharp.Models;

namespace TakumiSharp.Internal;

internal static class Renderer
{
  static readonly JsonSerializerOptions Json = new()
  {
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    // The native side has the lower limit of 64 nodes, and each node takes two levels here.
    MaxDepth = 256,
    Converters =
    {
      new JsonStringEnumConverter<ColorScheme>(JsonNamingPolicy.KebabCaseLower),
      new JsonStringEnumConverter<Dithering>(JsonNamingPolicy.KebabCaseLower)
    }
  };

  /// <summary>
  /// Loads a font from a file path.
  /// </summary>
  /// <param name="fontPath">Path to the font file</param>
  /// <exception cref="FileNotFoundException">Thrown when the font file is not found</exception>
  /// <exception cref="InvalidOperationException">Thrown when the font fails to load</exception>
  public static void LoadFont(string fontPath)
  {
    if (!File.Exists(fontPath))
    {
      throw new FileNotFoundException("Font file not found", fontPath);
    }

    byte[] fontData = File.ReadAllBytes(fontPath);
    LoadFont(fontData);
  }

  /// <summary>
  /// Loads a font from byte data.
  /// </summary>
  /// <param name="fontData">The font file bytes</param>
  /// <exception cref="InvalidOperationException">Thrown when the font fails to load</exception>
  public static unsafe void LoadFont(ReadOnlySpan<byte> fontData)
  {
    bool success;
    fixed (byte* dataPtr = fontData)
    {
      success = NativeBindings.global_font_context_load_and_store(dataPtr, (nuint)fontData.Length);
    }

    if (!success)
    {
      throw new InvalidOperationException($"Failed to load font data: {LastError()}");
    }
  }

  public static MeasuredNode Measure(NodeKind node, RenderOptions options)
    => JsonSerializer.Deserialize<MeasuredNode>(Render("layout", [new AnimationScene(node, 0)], options), Json)!;

  /// <param name="output">A variant of <c>Output</c> in takumi-native, in camel case</param>
  /// <exception cref="InvalidOperationException">Thrown when rendering fails</exception>
  public static unsafe byte[] Render<TOptions>(string output, IReadOnlyList<AnimationScene> scenes, TOptions options)
    where TOptions : DrawOptions
  {
    if (options.Quality is < 0 or > 100)
    {
      throw new ArgumentOutOfRangeException("quality", options.Quality, "Quality must be between 0 and 100");
    }

    byte[] request = [.. JsonSerializer.SerializeToUtf8Bytes(new { output, scenes, options }, Json), 0];

    byte* result;
    nuint length;
    var images = options.Images;
    var resources = new ImageResource[images?.Count ?? 0];
    var pins = new List<System.Buffers.MemoryHandle>(resources.Length * 2);
    try
    {
      foreach (var (src, data) in images ?? new Dictionary<string, byte[]>())
      {
        var srcPin = System.Text.Encoding.UTF8.GetBytes(src + '\0').AsMemory().Pin();
        pins.Add(srcPin);
        var dataPin = data.AsMemory().Pin();
        pins.Add(dataPin);
        resources[pins.Count / 2 - 1] = new ImageResource { src = (byte*)srcPin.Pointer, data = (byte*)dataPin.Pointer, len = (nuint)data.Length };
      }

      fixed (byte* requestPtr = request)
      fixed (ImageResource* resourcesPtr = resources)
      {
        result = NativeBindings.render(requestPtr, resourcesPtr, (nuint)resources.Length, &length);
      }
    }
    finally
    {
      pins.ForEach(pin => pin.Dispose());
    }

    if (result == null)
    {
      throw new InvalidOperationException($"Failed to render node: {LastError()}");
    }

    try
    {
      return new ReadOnlySpan<byte>(result, checked((int)length)).ToArray();
    }
    finally
    {
      NativeBindings.free_buffer(result, length);
    }
  }

  static unsafe string LastError() => Marshal.PtrToStringUTF8((nint)NativeBindings.get_last_error()) ?? "Unknown error";
}
