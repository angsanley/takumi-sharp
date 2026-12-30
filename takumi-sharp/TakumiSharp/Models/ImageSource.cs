using TakumiSharp.Internal;

namespace TakumiSharp.Models;

/// <summary>An image that renders can draw. Use the same object for every render.</summary>
public sealed class ImageSource : INativeObject, IDisposable
{
    readonly ObjectHandle handle;

    internal ImageSource(ObjectHandle handle) => this.handle = handle;

    ObjectHandle INativeObject.Handle => handle;

    /// <summary>Loads a PNG, JPEG, WebP, GIF or SVG file.</summary>
    public static ImageSource FromBytes(byte[] bytes)
        => new(Native.Create("imageSourceFromBytes", new { bytes = new Bytes(bytes) }));

    public (float Width, float Height) Dimensions()
        => Native.Call<float[]>("imageSourceDimensions", new { image = this }) is [var width, var height] ? (width, height) : default;

    public void Dispose() => handle.Dispose();
}

/// <summary>Pixels to draw without decoding.</summary>
public sealed class RgbaImage : INativeObject, IDisposable
{
    readonly ObjectHandle handle;

    /// <param name="data">Rows of 4 bytes per pixel: red, green, blue and alpha.</param>
    /// <param name="premultiplied">Whether the colors are already multiplied by alpha.</param>
    public RgbaImage(byte[] data, int width, int height, bool premultiplied)
        => handle = Native.Create("rgbaImageNew", new { data = new Bytes(data), width, height, premultiplied });

    ObjectHandle INativeObject.Handle => handle;

    public void Dispose() => handle.Dispose();
}

/// <summary>Where an image node gets its image from.</summary>
public sealed class ImageSourceInput
{
    ImageSourceInput(object value) => Value = value;

    internal object Value { get; }

    /// <summary>A data URI, or a key of <see cref="RenderOptions.Images"/>. Takumi never reads files or URLs itself.</summary>
    public static ImageSourceInput Url(string url) => new(url);

    /// <summary>The bytes of an image file. A broken file is not drawn, while <see cref="ImageSource.FromBytes"/> throws.</summary>
    public static ImageSourceInput Buffer(byte[] data) => new(data);

    public static ImageSourceInput Rgba(RgbaImage image) => new(image);

    public static ImageSourceInput Loaded(ImageSource source) => new(source);
}

/// <summary>The image of an image node.</summary>
public sealed class ImageData(ImageSourceInput src)
{
    public ImageSourceInput Src { get; set; } = src;

    /// <summary>The width in pixels, in place of the image's own.</summary>
    public float? Width { get; set; }

    /// <summary>The height in pixels, in place of the image's own.</summary>
    public float? Height { get; set; }

    public static implicit operator ImageData(string src) => new(ImageSourceInput.Url(src));

    public static implicit operator ImageData(byte[] data) => new(ImageSourceInput.Buffer(data));

    public static implicit operator ImageData(ImageSource source) => new(ImageSourceInput.Loaded(source));

    public static implicit operator ImageData((string Src, float? Width, float? Height) image)
        => new(ImageSourceInput.Url(image.Src)) { Width = image.Width, Height = image.Height };
}
