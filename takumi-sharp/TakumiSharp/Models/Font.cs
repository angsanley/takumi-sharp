namespace TakumiSharp.Models;

/// <summary>
/// What a font loads as, in place of what its file says.
/// </summary>
public class FontOptions
{
    /// <summary>The family name.</summary>
    public string? Name { get; set; }

    /// <summary>The CSS weight, such as 400.</summary>
    public float? Weight { get; set; }

    /// <summary>The CSS <c>font-style</c>, such as <c>italic</c>.</summary>
    public string? Style { get; set; }
}

public record RegisteredFamily(string Name, IReadOnlyList<RegisteredFace> Faces);

/// <param name="Width">A percentage of the normal width.</param>
/// <param name="Index">The position in a font collection file.</param>
public record RegisteredFace(float Weight, string Style, float Width, int Index);
