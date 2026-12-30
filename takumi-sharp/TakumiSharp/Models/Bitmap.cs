using System.Text.Json.Serialization;
using TakumiSharp.Internal;

namespace TakumiSharp.Models;

/// <summary>The pixels that a render draws, in rows of 4 bytes per pixel: red, green, blue and alpha.</summary>
public sealed class Bitmap
{
    internal Bitmap(int width, int height, byte[] data) => (Width, Height, Data) = (width, height, new Bytes(data));

    public int Width { get; }

    public int Height { get; }

    [JsonInclude] internal Bytes Data { get; }

    public ReadOnlySpan<byte> AsRaw() => Data.Data;

    /// <summary>Returns the pixels without a copy. Do not use the bitmap after you change them.</summary>
    public byte[] IntoRaw() => Data.Data;

    /// <returns>Null when the length of <paramref name="data"/> is not <c>width * height * 4</c>.</returns>
    public static Bitmap? FromRaw(int width, int height, byte[] data)
        => width >= 0 && height >= 0 && data.Length == (long)width * height * 4 ? new Bitmap(width, height, data) : null;

    /// <returns>Null when the region is empty or does not fit in the bitmap.</returns>
    public Bitmap? Crop(int x, int y, int width, int height)
    {
        if (x < 0 || y < 0 || width <= 0 || height <= 0 || width > Width - x || height > Height - y) return null;

        var cropped = new byte[width * height * 4];
        for (int row = 0; row < height; row++)
            AsRaw().Slice(((y + row) * Width + x) * 4, width * 4).CopyTo(cropped.AsSpan(row * width * 4));
        return new Bitmap(width, height, cropped);
    }
}

/// <summary>0 to 100 for lossy formats, where higher is better and larger. Higher values become 100.</summary>
public sealed record Quality(byte Value = 75)
{
    byte Value { get; } = Math.Min(Value, (byte)100);

    public byte Get() => Value;
}

public sealed record OutputFormat
{
    OutputFormat(string type, Quality? quality = null) => (Type, QualityValue) = (type, quality?.Get());

    [JsonInclude] internal string Type { get; }

    [JsonInclude, JsonPropertyName("quality")] internal byte? QualityValue { get; }

    public static OutputFormat Png { get; } = new("png");

    /// <summary>JPEG, which has no transparency.</summary>
    public static OutputFormat Jpeg(Quality quality) => new("jpeg", quality);

    /// <summary>Lossy WebP.</summary>
    public static OutputFormat WebP(Quality quality) => new("webP", quality);

    public static OutputFormat WebPLossless { get; } = new("webPLossless");

    public static OutputFormat Ico { get; } = new("ico");

    /// <summary>The MIME type.</summary>
    public string ContentType() => Type switch
    {
        "png" => "image/png",
        "jpeg" => "image/jpeg",
        "ico" => "image/x-icon",
        _ => "image/webp"
    };
}
