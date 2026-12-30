namespace TakumiSharp.Models;

public sealed class RenderOptions
{
    public required Viewport Viewport { get; set; }

    public required Fonts Fonts { get; set; }

    public required Node Node { get; set; }

    /// <summary>Whether to draw the borders of every box.</summary>
    public bool DrawDebugBorder { get; set; }

    /// <summary>The images, by the image node <c>src</c> or CSS <c>url()</c> that names them. Takumi never reads files or URLs itself.</summary>
    public IReadOnlyDictionary<string, ImageSource>? Images { get; set; }

    /// <summary>Images to draw in place of characters such as emoji: the character, then a data URI or a key of <see cref="Images"/>.</summary>
    public IReadOnlyDictionary<string, string>? GraphemeImages { get; set; }

    /// <summary>By default <see cref="Cache.Shared"/>.</summary>
    public Cache? Cache { get; set; }

    public StyleSheet? Stylesheet { get; set; }

    /// <summary>The time in milliseconds at which to draw CSS animations.</summary>
    public long TimeMs { get; set; }

    /// <summary>Smooths visible bands in gradients.</summary>
    public DitheringAlgorithm Dithering { get; set; }

    /// <summary>The font families to try in order for text that has no other font. By default all registered fonts are tried.</summary>
    public IReadOnlyList<string>? FontFamilies { get; set; }

    /// <summary>The BCP 47 language of the text, such as <c>ja</c>. A node can set its own.</summary>
    public string? Lang { get; set; }
}

public sealed class SvgOptions
{
    public required Viewport Viewport { get; set; }

    public required Fonts Fonts { get; set; }

    public required Node Node { get; set; }

    /// <inheritdoc cref="RenderOptions.Images"/>
    public IReadOnlyDictionary<string, ImageSource>? Images { get; set; }

    /// <inheritdoc cref="RenderOptions.GraphemeImages"/>
    public IReadOnlyDictionary<string, string>? GraphemeImages { get; set; }

    /// <inheritdoc cref="RenderOptions.Cache"/>
    public Cache? Cache { get; set; }

    public StyleSheet? Stylesheet { get; set; }

    /// <inheritdoc cref="RenderOptions.TimeMs"/>
    public long TimeMs { get; set; }

    /// <inheritdoc cref="RenderOptions.FontFamilies"/>
    public IReadOnlyList<string>? FontFamilies { get; set; }

    /// <inheritdoc cref="RenderOptions.Lang"/>
    public string? Lang { get; set; }
}

/// <summary>One part of an animation.</summary>
public sealed class SequentialScene
{
    public required RenderOptions Options { get; set; }

    public required int DurationMs { get; set; }
}

/// <summary>The size in pixels. A null width or height fits the content.</summary>
public sealed class Viewport(int? width, int? height)
{
    public ViewportSize Size { get; set; } = new(width, height);

    /// <summary>The root font size in pixels, which <c>em</c> and <c>rem</c> units use.</summary>
    public float FontSize { get; set; } = 16;

    public float DevicePixelRatio { get; set; } = 1;

    /// <summary>What <c>prefers-color-scheme</c> matches.</summary>
    public ColorScheme ColorScheme { get; set; }
}

public readonly record struct ViewportSize(int? Width, int? Height);

public enum ColorScheme
{
    Light,
    Dark
}

public enum DitheringAlgorithm
{
    None,
    OrderedBayer
}
