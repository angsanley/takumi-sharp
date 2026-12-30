using System.Text.Json.Serialization;

namespace TakumiSharp.Models;

/// <summary>
/// The options that images, SVG documents, layouts and animations share.
/// </summary>
public abstract class DrawOptions
{
    /// <summary>The width in pixels, or null to fit the content.</summary>
    public int? Width { get; set; }

    /// <summary>The height in pixels, or null to fit the content.</summary>
    public int? Height { get; set; }

    /// <summary>The root font size in pixels, which <c>em</c> and <c>rem</c> units use.</summary>
    public float FontSize { get; set; } = 16f;

    public float DevicePixelRatio { get; set; } = 1f;

    /// <summary>0 to 100 for JPEG and WebP, ignored by other formats. By default JPEG uses 75 and WebP is lossless.</summary>
    public int? Quality { get; set; }

    /// <summary>Whether WebP is lossless. By default it is, unless <see cref="Quality"/> is set.</summary>
    public bool? Lossless { get; set; }

    /// <summary>Encoded image bytes keyed by the <c>Src</c> or CSS <c>url()</c> that references them. Takumi never reads files or URLs itself.</summary>
    [JsonIgnore]
    public IReadOnlyDictionary<string, byte[]>? Images { get; set; }

    /// <summary>Images to draw in place of characters such as emoji: the character, then a data URI or a key of <see cref="Images"/>.</summary>
    public IReadOnlyDictionary<string, string>? GraphemeImages { get; set; }

    /// <summary>CSS stylesheets, which match nodes by <c>TagName</c>, <c>ClassName</c>, <c>Id</c> and <c>Attributes</c>.</summary>
    public IReadOnlyList<string>? Css { get; set; }

    /// <summary>The font families to try in order. By default all loaded fonts are tried.</summary>
    public IReadOnlyList<string>? FontFamilies { get; set; }

    /// <summary>The BCP 47 language of the text, such as <c>ja</c>. A node can set its own.</summary>
    public string? Lang { get; set; }

    /// <summary>What <c>prefers-color-scheme</c> matches.</summary>
    public ColorScheme ColorScheme { get; set; }

    /// <summary>Whether to draw the borders of every box.</summary>
    public bool DrawDebugBorder { get; set; }
}

public class RenderOptions : DrawOptions
{
    [JsonIgnore]
    public ImageFormat Format { get; set; } = ImageFormat.WebP;

    /// <summary>Smooths visible bands in gradients.</summary>
    public Dithering Dithering { get; set; }

    /// <summary>The time in milliseconds at which to draw CSS animations.</summary>
    public long TimeMs { get; set; }
}

/// <summary>
/// Set a <c>Width</c> and <c>Height</c>, because every scene must have the same size.
/// </summary>
public class AnimationOptions : DrawOptions
{
    [JsonIgnore]
    public AnimationFormat Format { get; set; } = AnimationFormat.WebP;

    /// <summary>Frames per second, at most 50 for GIF and 90 for the other formats.</summary>
    public required int Fps { get; set; }
}

public record AnimationScene(NodeKind Node, int DurationMs);

public enum ColorScheme
{
    Light,
    Dark
}

public enum Dithering
{
    None,
    OrderedBayer
}
