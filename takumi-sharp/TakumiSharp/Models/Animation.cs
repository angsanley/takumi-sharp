using System.Text.Json.Serialization;

namespace TakumiSharp.Models;

public sealed record AnimationFrame(Bitmap Image, int DurationMs);

public sealed record AnimationFormat
{
    AnimationFormat(string type, object options) => (Type, Options) = (type, options);

    [JsonInclude] internal string Type { get; }

    [JsonInclude] internal object Options { get; }

    public static AnimationFormat WebP(AnimatedWebpOptions options) => new("webP", options);

    public static AnimationFormat Apng(AnimatedPngOptions options) => new("apng", options);

    public static AnimationFormat Gif(AnimatedGifOptions options) => new("gif", options);

    /// <summary>The highest frame rate that viewers play at the correct speed.</summary>
    public int MaxFps() => Type == "gif" ? 50 : 90;
}

public sealed class AnimatedWebpOptions
{
    /// <summary>Whether frames blend with the frames before them.</summary>
    public bool Blend { get; set; } = true;

    /// <summary>Whether each frame clears before the next one.</summary>
    public bool Dispose { get; set; }

    /// <summary>How many times to play. Null plays without end.</summary>
    public int? LoopCount { get; set; }

    /// <summary>Whether to ignore <see cref="Quality"/> and keep every pixel.</summary>
    public bool Lossless { get; set; }

    /// <summary>0 to 100.</summary>
    public byte Quality { get; set; } = 75;

    /// <summary>0, the fastest, to 6, the smallest output. The default is 1.</summary>
    public byte? Speed { get; set; }
}

public sealed class AnimatedPngOptions
{
    /// <inheritdoc cref="AnimatedWebpOptions.LoopCount"/>
    public int? LoopCount { get; set; }
}

public sealed class AnimatedGifOptions
{
    /// <inheritdoc cref="AnimatedWebpOptions.LoopCount"/>
    public int? LoopCount { get; set; }
}
