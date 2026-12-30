using System.Text.Json;
using System.Text.Json.Serialization;
using TakumiSharp.Internal;

namespace TakumiSharp.Models;

/// <summary>
/// A box, an image or a piece of text. Each <c>With</c> method returns a changed copy.
/// </summary>
public sealed class Node
{
    Node(NodeKind kind) => Kind = kind;

    [JsonIgnore]
    public NodeKind Kind { get; }

    // The JSON of a node has the fields of its kind next to its own.
    [JsonInclude, JsonPropertyName("type")]
    internal string KindName => Kind switch { NodeKind.Container => "container", NodeKind.Image => "image", _ => "text" };
    [JsonInclude, JsonPropertyName("children")] internal IReadOnlyList<Node>? KindChildren => (Kind as NodeKind.Container)?.Children;
    [JsonInclude, JsonPropertyName("text")] internal string? KindText => (Kind as NodeKind.Text)?.Data.Text;
    [JsonInclude, JsonPropertyName("src")] internal ImageSourceInput? KindSrc => (Kind as NodeKind.Image)?.Data.Src;
    [JsonInclude, JsonPropertyName("width")] internal float? KindWidth => (Kind as NodeKind.Image)?.Data.Width;
    [JsonInclude, JsonPropertyName("height")] internal float? KindHeight => (Kind as NodeKind.Image)?.Data.Height;

    [JsonInclude] internal string? TagName { get; private set; }
    [JsonInclude] internal string? ClassName { get; private set; }
    [JsonInclude] internal string? Id { get; private set; }
    [JsonInclude] internal IReadOnlyDictionary<string, string>? Attributes { get; private set; }
    [JsonInclude] internal Direction? Dir { get; private set; }
    [JsonInclude] internal string? Lang { get; private set; }
    [JsonInclude] internal Style? Preset { get; private set; }
    [JsonInclude] internal Style? Style { get; private set; }
    [JsonInclude] internal TailwindValues? Tw { get; private set; }

    /// <summary>
    /// Groups other nodes. Its <c>display</c> is <c>inline</c> by default, as in CSS.
    /// </summary>
    public static Node Container(IReadOnlyList<Node> children) => new(new NodeKind.Container(children));

    /// <summary>Displays an image.</summary>
    public static Node Image(ImageData data) => new(new NodeKind.Image(data));

    /// <summary>Displays text.</summary>
    public static Node Text(string text) => new(new NodeKind.Text(new TextData(text)));

    /// <summary>Sets the element name that CSS selectors match.</summary>
    public Node WithTagName(string tagName) => With(node => node.TagName = tagName);

    /// <summary>Sets the class names, with spaces between them.</summary>
    public Node WithClassName(string className) => With(node => node.ClassName = className);

    public Node WithId(string id) => With(node => node.Id = id);

    /// <summary>Sets the attributes that CSS selectors match.</summary>
    public Node WithAttributes(IReadOnlyDictionary<string, string> attributes) => With(node => node.Attributes = attributes);

    /// <summary>Sets the text direction.</summary>
    public Node WithDir(Direction dir) => With(node => node.Dir = dir);

    /// <summary>Sets the BCP 47 language of the text, such as <c>ja</c>.</summary>
    public Node WithLang(string lang) => With(node => node.Lang = lang);

    /// <summary>Sets the default style, which every other style overrides.</summary>
    public Node WithPreset(Style preset) => With(node => node.Preset = preset);

    public Node WithStyle(Style style) => With(node => node.Style = style);

    /// <summary>Sets the Tailwind CSS classes.</summary>
    public Node WithTw(TailwindValues tw) => With(node => node.Tw = tw);

    /// <summary>Lists each image URL in the node, its children and their styles.</summary>
    public IReadOnlyList<string> ImageUrls() => Native.Call<List<string>>("nodeImageUrls", new { node = this });

    Node With(Action<Node> change)
    {
        var copy = (Node)MemberwiseClone();
        change(copy);
        return copy;
    }
}

public abstract record NodeKind
{
    NodeKind() { }

    public sealed record Container(IReadOnlyList<Node> Children) : NodeKind;

    public sealed record Image(ImageData Data) : NodeKind;

    public sealed record Text(TextData Data) : NodeKind;
}

public sealed record TextData(string Text);

public enum Direction
{
    Ltr,
    Rtl
}

/// <summary>Tailwind CSS classes, with spaces between them.</summary>
[JsonConverter(typeof(TailwindValuesConverter))]
public sealed record TailwindValues(string Value)
{
    public static implicit operator TailwindValues(string value) => new(value);
}

internal sealed class TailwindValuesConverter : JsonConverter<TailwindValues>
{
    public override TailwindValues Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => throw new NotSupportedException();

    public override void Write(Utf8JsonWriter writer, TailwindValues value, JsonSerializerOptions options) => writer.WriteStringValue(value.Value);
}
