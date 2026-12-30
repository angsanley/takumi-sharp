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

  /// <exception cref="InvalidOperationException">Thrown when the font fails to load</exception>
  public static unsafe IReadOnlyList<RegisteredFamily> LoadFont(ReadOnlySpan<byte> fontData, FontOptions? options)
  {
    byte* result;
    nuint length;
    fixed (byte* dataPtr = fontData)
    fixed (byte* optionsPtr = ToJson(options ?? new FontOptions()))
    {
      result = NativeBindings.load_font(dataPtr, (nuint)fontData.Length, optionsPtr, &length);
    }

    return JsonSerializer.Deserialize<List<RegisteredFamily>>(TakeBuffer(result, length, "Failed to load font data"), Json)!;
  }

  public static unsafe bool UnregisterFont(string family)
  {
    fixed (byte* familyPtr = System.Text.Encoding.UTF8.GetBytes(family + '\0'))
    {
      return NativeBindings.unregister_font(familyPtr);
    }
  }

  public static T RenderJson<T>(string output, NodeKind node, RenderOptions? options)
    => JsonSerializer.Deserialize<T>(Render(output, [new AnimationScene(node, 0)], options ?? new RenderOptions()), Json)!;

  /// <param name="output">A variant of <c>Output</c> in takumi-native, in camel case</param>
  /// <exception cref="InvalidOperationException">Thrown when rendering fails</exception>
  public static unsafe byte[] Render<TOptions>(string output, IReadOnlyList<AnimationScene> scenes, TOptions options)
    where TOptions : DrawOptions
  {
    if (options.Quality is < 0 or > 100)
    {
      throw new ArgumentOutOfRangeException("quality", options.Quality, "Quality must be between 0 and 100");
    }

    byte[] request = ToJson(new { output, scenes, options });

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

    return TakeBuffer(result, length, "Failed to render node");
  }

  /// <summary>Null-terminated, for the native side.</summary>
  static byte[] ToJson<T>(T value) => [.. JsonSerializer.SerializeToUtf8Bytes(value, Json), 0];

  static unsafe byte[] TakeBuffer(byte* data, nuint length, string failure)
  {
    if (data == null)
    {
      throw new InvalidOperationException($"{failure}: {Marshal.PtrToStringUTF8((nint)NativeBindings.get_last_error()) ?? "Unknown error"}");
    }

    try
    {
      return new ReadOnlySpan<byte>(data, checked((int)length)).ToArray();
    }
    finally
    {
      NativeBindings.free_buffer(data, length);
    }
  }
}
