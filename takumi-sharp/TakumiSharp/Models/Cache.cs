using TakumiSharp.Internal;

namespace TakumiSharp.Models;

/// <summary>What renders keep for later renders, such as decoded images and glyphs.</summary>
public sealed class Cache : INativeObject, IDisposable
{
    readonly ObjectHandle handle;

    public Cache() : this(new CacheOptions()) { }

    public Cache(CacheOptions options) : this(Native.Create("cacheNew", options)) { }

    Cache(ObjectHandle handle) => this.handle = handle;

    ObjectHandle INativeObject.Handle => handle;

    /// <summary>The cache that every render without its own uses.</summary>
    public static Cache Shared() => new(Native.Create("cacheShared", null));

    public CacheStats Stats() => Native.Call<CacheStats>("cacheStats", new { cache = this });

    /// <summary>Decodes an image, or returns the decoded image that the cache holds.</summary>
    public ImageSource DecodeImage(byte[] bytes, ImageCacheMode mode)
        => new(Native.Create("cacheDecodeImage", new { cache = this, bytes = new Bytes(bytes), mode }));

    /// <summary>Parses stylesheets and drops invalid rules, or returns the result that the cache holds.</summary>
    public StyleSheet ParseStylesheet(IEnumerable<string> sources)
        => new(Native.Create("cacheParseStylesheet", new { cache = this, sources }));

    /// <summary>Releases this reference. Renders that use the cache keep it alive, and the shared cache stays.</summary>
    public void Dispose() => handle.Dispose();
}

public sealed class CacheOptions
{
    /// <summary>128 MiB.</summary>
    public const long DefaultMaxBytes = 128 << 20;

    /// <summary>The approximate size limit of the cache. 0 keeps nothing.</summary>
    public long MaxBytes { get; set; } = DefaultMaxBytes;

    public ImageCacheMode Images { get; set; }

    public ImageCacheMode Glyphs { get; set; }

    public ImageCacheMode Fonts { get; set; }
}

public enum ImageCacheMode
{
    /// <summary>Keeps the data until the cache needs the space.</summary>
    Auto,

    /// <summary>Keeps nothing.</summary>
    None
}

public sealed record CacheStats(CacheMemoryStats Memory, CacheKindStats Images, CacheKindStats Glyphs, CacheKindStats Fonts);

/// <param name="Current">The bytes that the cache holds.</param>
/// <param name="High">The most bytes that the cache held.</param>
public sealed record CacheMemoryStats(long Current, long High);

public sealed record CacheKindStats(long Current, long Hits, long Misses, long Evictions);
