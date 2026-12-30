using TakumiSharp.Internal;

namespace TakumiSharp.Models;

/// <summary>
/// CSS rules, which match nodes by tag name, class name, id and attributes. Use the same object for every render.
/// </summary>
public sealed class StyleSheet : INativeObject, IDisposable
{
    readonly ObjectHandle handle;

    internal StyleSheet(ObjectHandle handle) => this.handle = handle;

    ObjectHandle INativeObject.Handle => handle;

    /// <summary>Parses CSS. Throws when a rule is invalid.</summary>
    public static StyleSheet Parse(string css) => ParseList([css]);

    /// <summary>Parses CSS and drops invalid rules, as a browser does.</summary>
    public static StyleSheet ParseLoosy(string css) => ParseListLoosy([css]);

    /// <summary>Parses each stylesheet and joins them in order. Throws when a rule is invalid.</summary>
    public static StyleSheet ParseList(IEnumerable<string> stylesheets)
        => new(Native.Create("styleSheetParseList", new { sources = stylesheets }));

    /// <summary>Parses each stylesheet, drops invalid rules, and joins them in order.</summary>
    public static StyleSheet ParseListLoosy(IEnumerable<string> stylesheets)
        => new(Native.Create("styleSheetParseListLoosy", new { sources = stylesheets }));

    public void Dispose() => handle.Dispose();
}
