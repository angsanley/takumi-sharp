using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TakumiSharp.Bindings;
using TakumiSharp.Models;

namespace TakumiSharp.Internal;

/// <summary>A model that stands for an object on the native side.</summary>
internal interface INativeObject
{
  ObjectHandle Handle { get; }
}

internal sealed unsafe class ObjectHandle : SafeHandle
{
  public ObjectHandle(void* pointer) : base(0, true) => SetHandle((nint)pointer);

  public override bool IsInvalid => handle == 0;

  protected override bool ReleaseHandle()
  {
    NativeBindings.free_object((void*)handle);
    return true;
  }
}

/// <summary>Bytes that a request passes next to its JSON.</summary>
internal readonly record struct Bytes(byte[] Data);

internal static unsafe class Native
{
  public delegate T Reader<T>(byte* data, nuint length);

  static readonly JsonSerializerOptions Json = new()
  {
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    // The native side has the lower limit of 64 nodes, and each node takes two levels here.
    MaxDepth = 256,
    Converters =
    {
      new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower),
      new RuneConverter(),
      new BytesConverter(),
      new ObjectConverter<Fonts>(),
      new ObjectConverter<Cache>(),
      new ObjectConverter<ImageSource>(),
      new ObjectConverter<StyleSheet>(),
      new ImageSourceInputConverter()
    }
  };

  /// <summary>What the JSON that this thread writes refers to by index.</summary>
  [ThreadStatic] static List<byte[]>? blobs;
  [ThreadStatic] static List<ObjectHandle>? objects;

  /// <param name="request">A variant of <c>Request</c> in takumi-native, in camel case</param>
  /// <param name="arguments">The fields of the variant, or null if it has none</param>
  public static T Call<T>(string request, object? arguments)
    => Call(request, arguments, (data, length) => JsonSerializer.Deserialize<T>(new ReadOnlySpan<byte>(data, checked((int)length)), Json)!);

  public static byte[] CallBytes(string request, object arguments)
    => Call(request, arguments, (data, length) => new ReadOnlySpan<byte>(data, checked((int)length)).ToArray());

  public static T Call<T>(string request, object? arguments, Reader<T> read)
  {
    var result = Send(request, arguments);
    try
    {
      return read(result.data, result.len);
    }
    finally
    {
      NativeBindings.free_buffer(result.data, result.len);
    }
  }

  public static ObjectHandle Create(string request, object? arguments)
  {
    var result = Send(request, arguments);
    NativeBindings.free_buffer(result.data, result.len);
    return new ObjectHandle(result.@object);
  }

  /// <exception cref="InvalidOperationException">Thrown when the native side returns an error</exception>
  static CallResult Send(string request, object? arguments)
  {
    var requestBlobs = blobs = [];
    var requestObjects = objects = [];
    byte[] json = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object?> { [request] = arguments }, Json);
    // An idle thread must not keep large buffers alive.
    blobs = null;
    objects = null;

    var pins = new List<GCHandle>(requestBlobs.Count);
    int held = 0;
    try
    {
      var blobPointers = new Blob[requestBlobs.Count];
      for (int i = 0; i < blobPointers.Length; i++)
      {
        pins.Add(GCHandle.Alloc(requestBlobs[i], GCHandleType.Pinned));
        blobPointers[i] = new Blob { data = (byte*)pins[i].AddrOfPinnedObject(), len = (nuint)requestBlobs[i].Length };
      }

      var objectPointers = new nint[requestObjects.Count];
      for (; held < objectPointers.Length; held++)
      {
        // Throws when the object is disposed, and keeps another thread from disposing it during the call.
        bool added = false;
        requestObjects[held].DangerousAddRef(ref added);
        objectPointers[held] = requestObjects[held].DangerousGetHandle();
      }

      CallResult result;
      fixed (byte* jsonPointer = json)
      fixed (Blob* blobsPointer = blobPointers)
      fixed (nint* objectsPointer = objectPointers)
      {
        result = NativeBindings.call(
          new Blob { data = jsonPointer, len = (nuint)json.Length },
          blobsPointer, (nuint)blobPointers.Length,
          (void**)objectsPointer, (nuint)objectPointers.Length);
      }

      if (result.is_error == 0) return result;

      string message = Encoding.UTF8.GetString(result.data, (int)result.len);
      NativeBindings.free_buffer(result.data, result.len);
      throw new InvalidOperationException(message);
    }
    finally
    {
      for (int i = 0; i < held; i++) requestObjects[i].DangerousRelease();
      foreach (var pin in pins) pin.Free();
    }
  }

  static int Add<T>(List<T> list, T item)
  {
    list.Add(item);
    return list.Count - 1;
  }

  sealed class BytesConverter : JsonConverter<Bytes>
  {
    public override Bytes Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => throw new NotSupportedException();

    public override void Write(Utf8JsonWriter writer, Bytes value, JsonSerializerOptions options)
      => writer.WriteNumberValue(Add(blobs!, value.Data));
  }

  sealed class ObjectConverter<T> : JsonConverter<T> where T : INativeObject
  {
    public override T Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => throw new NotSupportedException();

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
      => writer.WriteNumberValue(Add(objects!, value.Handle));
  }

  sealed class ImageSourceInputConverter : JsonConverter<ImageSourceInput>
  {
    public override ImageSourceInput Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => throw new NotSupportedException();

    public override void Write(Utf8JsonWriter writer, ImageSourceInput value, JsonSerializerOptions options)
      => writer.WriteStringValue(value.Value switch
      {
        byte[] bytes => $"\0blob:{Add(blobs!, bytes)}",
        INativeObject image => $"\0object:{Add(objects!, image.Handle)}",
        var url => (string)url
      });
  }

  sealed class RuneConverter : JsonConverter<Rune>
  {
    public override Rune Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
      => Rune.GetRuneAt(reader.GetString()!, 0);

    public override void Write(Utf8JsonWriter writer, Rune value, JsonSerializerOptions options) => throw new NotSupportedException();
  }
}
