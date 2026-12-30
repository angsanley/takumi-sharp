namespace TakumiSharp.Models;

/// <summary>
/// The size and place of a node after layout, in device pixels.
/// </summary>
/// <param name="Transform">A CSS <c>matrix(a, b, c, d, e, f)</c>, where <c>e</c> and <c>f</c> are the x and y position.</param>
/// <param name="Runs">The pieces of text that the node draws.</param>
public record MeasuredNode(
    float Width,
    float Height,
    IReadOnlyList<float> Transform,
    IReadOnlyList<MeasuredNode> Children,
    IReadOnlyList<MeasuredTextRun> Runs);

public record MeasuredTextRun(string Text, float X, float Y, float Width, float Height);
