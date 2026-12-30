using System.Text;
using System.Text.Json.Serialization;

namespace TakumiSharp.Models;

/// <param name="Images">Each <c>src</c> and CSS <c>url()</c> that <see cref="RenderOptions.Images"/> has to provide, whether it does or not.</param>
/// <param name="FontFiles">The <c>@font-face</c> files to pass to <see cref="Fonts.LoadFontFile"/>.</param>
/// <param name="LoadedFontFiles">The loaded <c>@font-face</c> files that the text uses.</param>
/// <param name="MissingCharacters">The characters that no font draws. Register a font for them.</param>
/// <param name="Fallbacks">The graphemes that hold a missing character, which <see cref="RenderOptions.GraphemeImages"/> can draw as images.</param>
/// <param name="UnresolvedFamilies">The font families that no registered font has.</param>
/// <param name="IgnoredDeclarations">The CSS that is misspelled, invalid or not supported.</param>
public sealed record RenderNeeds(
    IReadOnlyList<string> Images,
    IReadOnlyList<string> FontFiles,
    IReadOnlyList<string> LoadedFontFiles,
    IReadOnlyList<Rune> MissingCharacters,
    IReadOnlyList<Fallback> Fallbacks,
    IReadOnlyList<string> UnresolvedFamilies,
    IReadOnlyList<IgnoredDeclaration> IgnoredDeclarations);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Emoji), "emoji")]
[JsonDerivedType(typeof(Text), "text")]
public abstract record Fallback(string Grapheme)
{
    public sealed record Emoji(string Grapheme) : Fallback(Grapheme);

    public sealed record Text(string Grapheme) : Fallback(Grapheme);
}

public sealed record IgnoredDeclaration(string Property, string Value, IgnoredReason Reason, DeclarationOrigin Origin);

public enum IgnoredReason
{
    UnknownProperty,
    InvalidValue,
    UnknownAtRule
}

public enum DeclarationOrigin
{
    StyleAttribute,
    StyleSheet,
    StyleObject
}
