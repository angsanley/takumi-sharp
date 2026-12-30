namespace TakumiSharp.Models;

/// <param name="Images">Each <c>Src</c> and CSS <c>url()</c> that <c>Images</c> has to provide, whether it does or not.</param>
/// <param name="MissingCharacters">The characters that no font draws. Load a font for them, or add emoji to <c>GraphemeImages</c>.</param>
/// <param name="UnresolvedFamilies">The font families that no loaded font has.</param>
/// <param name="IgnoredDeclarations">The CSS that is misspelled, invalid or not supported.</param>
public record RenderNeeds(
    IReadOnlyList<string> Images,
    IReadOnlyList<MissingCharacter> MissingCharacters,
    IReadOnlyList<string> UnresolvedFamilies,
    IReadOnlyList<IgnoredDeclaration> IgnoredDeclarations);

/// <param name="Type"><c>emoji</c> or <c>text</c>.</param>
public record MissingCharacter(string Type, string Grapheme);

/// <param name="Reason"><c>unknown-property</c>, <c>invalid-value</c> or <c>unknown-at-rule</c>.</param>
/// <param name="Origin"><c>style-sheet</c> or <c>style-object</c>.</param>
public record IgnoredDeclaration(string Property, string Value, string Reason, string Origin);
