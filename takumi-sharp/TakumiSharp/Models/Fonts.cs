using System.Text.Json.Serialization;
using TakumiSharp.Internal;

namespace TakumiSharp.Models;

/// <summary>
/// The fonts that a render can use. Register fonts once and use the same object for every render.
/// It is safe to register a font while another thread renders.
/// </summary>
public sealed class Fonts : INativeObject, IDisposable
{
    readonly ObjectHandle handle;

    /// <summary>
    /// No registered fonts. Geist, which is built in, draws the Latin text that they do not cover.
    /// </summary>
    public Fonts() => handle = Native.Create("fontsDefault", null);

    Fonts(ObjectHandle handle) => this.handle = handle;

    ObjectHandle INativeObject.Handle => handle;

    /// <summary>No registered fonts, with <paramref name="fonts"/> in place of Geist to draw the text that they do not cover.</summary>
    public static Fonts WithSystemFonts(IEnumerable<FontResource> fonts)
        => new(Native.Create("fontsWithSystemFonts", new { fonts }));

    /// <returns>The families in the font, whose names <c>FontFamily</c> and <see cref="UnregisterFamily"/> take.</returns>
    public IReadOnlyList<RegisteredFamily> Register(FontResource font)
        => Native.Call<List<RegisteredFamily>>("fontsRegister", new { fonts = this, font });

    /// <returns>Whether the family was registered.</returns>
    public bool UnregisterFamily(string family)
        => Native.Call<bool>("fontsUnregisterFamily", new { fonts = this, family });

    /// <summary>Provides a file of an <c>@font-face</c> rule, which <see cref="RenderNeeds.FontFiles"/> lists.</summary>
    public void LoadFontFile(string url, byte[] source)
        => Native.CallBytes("fontsLoadFontFile", new { fonts = this, url, source = new Bytes(source) });

    public void Dispose() => handle.Dispose();
}

/// <summary>A font file, and what it registers as.</summary>
public sealed class FontResource(byte[] source)
{
    [JsonInclude] internal Bytes Source { get; } = new(source);
    [JsonInclude, JsonPropertyName("infoOverride")] internal FontOverride? Info { get; private set; }
    [JsonInclude, JsonPropertyName("genericFamily")] internal string? Generic { get; private set; }
    [JsonInclude, JsonPropertyName("unicodeRange")] internal UnicodeRange[]? Ranges { get; private set; }

    /// <summary>Registers the font with other information than its file has.</summary>
    public FontResource OverrideInfo(FontOverride infoOverride)
    {
        Info = infoOverride;
        return this;
    }

    /// <summary>Makes a CSS generic family, such as <c>monospace</c>, use the font.</summary>
    public FontResource GenericFamily(GenericFamily genericFamily)
    {
        Generic = genericFamily.Keyword;
        return this;
    }

    /// <summary>Limits the font to some characters.</summary>
    public FontResource UnicodeRange(IEnumerable<UnicodeRange> unicodeRange)
    {
        Ranges = [.. unicodeRange];
        return this;
    }
}

/// <summary>What a font registers as, in place of what its file says.</summary>
public sealed class FontOverride
{
    public string? FamilyName { get; set; }

    /// <summary>The CSS weight, such as 400.</summary>
    public float? Weight { get; set; }

    /// <summary>The CSS <c>font-style</c>, such as <c>italic</c>.</summary>
    public string? Style { get; set; }

    /// <summary>A percentage of the normal width.</summary>
    public float? Width { get; set; }

    /// <summary>The default values of variation axes, by their OpenType tags.</summary>
    public IReadOnlyDictionary<string, float>? Axes { get; set; }
}

/// <summary>The code points from <paramref name="From"/> to <paramref name="To"/>, both included.</summary>
public readonly record struct UnicodeRange(int From, int To);

/// <summary>A CSS generic font family.</summary>
public sealed record GenericFamily
{
    GenericFamily(string keyword) => Keyword = keyword;

    internal string Keyword { get; }

    public static GenericFamily Serif { get; } = new("serif");
    public static GenericFamily SansSerif { get; } = new("sans-serif");
    public static GenericFamily Monospace { get; } = new("monospace");
    public static GenericFamily Cursive { get; } = new("cursive");
    public static GenericFamily Fantasy { get; } = new("fantasy");
    public static GenericFamily SystemUi { get; } = new("system-ui");
    public static GenericFamily UiSerif { get; } = new("ui-serif");
    public static GenericFamily UiSansSerif { get; } = new("ui-sans-serif");
    public static GenericFamily UiMonospace { get; } = new("ui-monospace");
    public static GenericFamily UiRounded { get; } = new("ui-rounded");
    public static GenericFamily Emoji { get; } = new("emoji");
    public static GenericFamily Math { get; } = new("math");
    public static GenericFamily FangSong { get; } = new("fangsong");
}

public sealed record RegisteredFamily(string Name, IReadOnlyList<RegisteredFace> Faces);

/// <param name="Style">The CSS <c>font-style</c>, such as <c>italic</c>.</param>
/// <param name="Width">A percentage of the normal width.</param>
/// <param name="Index">The position in a font collection file.</param>
public sealed record RegisteredFace(float Weight, string Style, float Width, int Index);
