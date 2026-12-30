using System.Text.Json;
using System.Text.Json.Serialization;

namespace TakumiSharp.Models;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ContainerNode), "container")]
[JsonDerivedType(typeof(ImageNode), "image")]
[JsonDerivedType(typeof(TextNode), "text")]
public abstract class NodeKind { }

public class ContainerNode : NodeKind
{
    [JsonPropertyName("preset")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Style? Preset { get; set; }

    [JsonPropertyName("style")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Style? Style { get; set; }

    [JsonPropertyName("children")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<NodeKind>? Children { get; set; }

    [JsonPropertyName("tw")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TailwindValues? Tw { get; set; }

}

public class ImageNode : NodeKind
{
    [JsonPropertyName("preset")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Style? Preset { get; set; }

    [JsonPropertyName("style")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Style? Style { get; set; }

    [JsonPropertyName("src")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string Src { get; set; } = string.Empty;

    [JsonPropertyName("width")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? Width { get; set; }

    [JsonPropertyName("height")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? Height { get; set; }

    [JsonPropertyName("tw")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TailwindValues? Tw { get; set; }

}

public class TextNode : NodeKind
{
    [JsonPropertyName("preset")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Style? Preset { get; set; }

    [JsonPropertyName("style")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Style? Style { get; set; }

    [JsonPropertyName("text")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("tw")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TailwindValues? Tw { get; set; }

}

/// <summary>
/// Tailwind CSS classes string. Parsed and applied at runtime.
/// </summary>
[JsonConverter(typeof(TailwindValuesConverter))]
public class TailwindValues
{
    public string Value { get; set; } = string.Empty;

    public TailwindValues() { }
    public TailwindValues(string value) => Value = value;

    public static implicit operator TailwindValues(string value) => new(value);
    public static implicit operator string(TailwindValues tw) => tw.Value;
}

public class TailwindValuesConverter : JsonConverter<TailwindValues>
{
    public override TailwindValues? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.GetString() is string s ? new TailwindValues(s) : null;

    public override void Write(Utf8JsonWriter writer, TailwindValues value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.Value);
}
