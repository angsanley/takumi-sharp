using System.Buffers.Binary;
using System.Text;
using TakumiSharp.Models;
using Xunit;

namespace TakumiSharp.Tests;

// Ported from the binding tests in takumi-napi/tests of https://github.com/kane50613/takumi (MIT OR Apache-2.0).
public class RenderTests
{
    static readonly byte[] Svg = Encoding.UTF8.GetBytes(
        "<svg xmlns='http://www.w3.org/2000/svg' width='64' height='64'><circle cx='32' cy='32' r='30' fill='red'/></svg>");

    static RenderTests() => Takumi.LoadFont(Path.Combine(AppContext.BaseDirectory, "font.ttf"));

    static byte[] Png(NodeKind node, int? width = 64, int? height = 64, float dpr = 1, Dictionary<string, byte[]>? images = null)
        => Takumi.Render(node, width, height, devicePixelRatio: dpr, format: ImageFormat.Png, images: images);

    static (int Width, int Height) Size(byte[] png)
        => (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));

    static ContainerNode Box(Style style) => new() { Style = style };

    static ImageNode Image(string src) => new() { Src = src, Width = 64, Height = 64 };

    static TextNode Text(int i) => new()
    {
        Text = $"concurrent render {i}",
        Style = new Style { Color = "#111827", BackgroundColor = $"rgb({i * 8}, {255 - i * 8}, 128)", FontSize = 32 }
    };

    [Theory]
    [InlineData(ImageFormat.Png, "89504E47")]
    [InlineData(ImageFormat.Jpeg, "FFD8FF")]
    [InlineData(ImageFormat.WebP, "52494646")]
    [InlineData(ImageFormat.Ico, "00000100")]
    public void Encodes_each_format(ImageFormat format, string magic)
        => Assert.StartsWith(magic, Convert.ToHexString(Takumi.Render(Image("a"), 64, 64, format: format, images: new Dictionary<string, byte[]> { ["a"] = Svg })));

    [Theory]
    [InlineData(ImageFormat.Jpeg)]
    [InlineData(ImageFormat.WebP)]
    public void Quality_changes_the_size(ImageFormat format)
    {
        int Length(int quality) => Takumi.Render(Text(1), 400, 100, format: format, quality: quality).Length;
        Assert.True(Length(1) < Length(100));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Rejects_a_quality_out_of_range(int quality)
        => Assert.Throws<ArgumentOutOfRangeException>(() => Takumi.Render(Text(1), 8, 8, quality: quality));

    [Fact]
    public void Sizes_the_output()
    {
        var box = Box(new Style { Width = 30, Height = 20, BackgroundColor = "red" });
        Assert.Equal((400, 100), Size(Png(box, 400, 100)));
        Assert.Equal((30, 20), Size(Png(box, null, null)));
        Assert.Equal((60, 40), Size(Png(box, null, null, dpr: 2)));
    }

    [Fact]
    public void Draws_text()
        => Assert.NotEqual(Png(new TextNode { Text = "" }), Png(new TextNode { Text = "Hé \"日本\" 😀" }));

    [Fact]
    public void Tailwind_and_style_draw_the_same()
        => Assert.Equal(
            Png(Box(new Style { Width = 16, Height = 16, BackgroundColor = "#ffffff" })),
            Png(new ContainerNode { Tw = "w-4 h-4 bg-white" }));

    [Fact]
    public void Longhand_wins_over_shorthand()
    {
        byte[] Padded(Style style)
        {
            style.Display = "flex";
            style.BackgroundColor = "blue";
            return Png(new ContainerNode { Style = style, Children = [Box(new Style { Width = 8, Height = 8, BackgroundColor = "red" })] });
        }

        Assert.Equal(
            Padded(new Style { PaddingTop = 0, PaddingRight = 20, PaddingBottom = 20, PaddingLeft = 20 }),
            Padded(new Style { PaddingTop = 0, Padding = 20 }));
    }

    [Fact]
    public void An_invalid_value_drops_only_its_declaration()
        => Assert.Equal(
            Png(Box(new Style { Width = 8, Height = 8, BackgroundColor = "red" })),
            Png(Box(new Style { Width = 8, Height = 8, BackgroundColor = "red", JustifyContent = 123, Color = "notacolor" })));

    [Fact]
    public void Inline_text_can_hold_a_nested_flex_container()
        => Png(new ContainerNode
        {
            Tw = "flex w-full h-full p-10",
            Children =
            [
                new ContainerNode
                {
                    Children = [new TextNode { Text = "Deployed" }, new ContainerNode { Tw = "flex gap-1 ml-2", Children = [Text(1), Text(2)] }]
                }
            ]
        }, 1200, 630);

    [Fact]
    public void Image_bytes_draw_the_same_as_a_data_uri()
    {
        var fromBytes = Png(Image("test://image"), images: new() { ["test://image"] = Svg });
        Assert.Equal(Png(Image("data:image/svg+xml;base64," + Convert.ToBase64String(Svg))), fromBytes);
        Assert.NotEqual(Png(Image("test://missing")), fromBytes);
    }

    [Fact]
    public void Css_url_uses_the_image_bytes()
    {
        var box = Box(new Style { Width = 64, Height = 64, BackgroundImage = "url(bg)" });
        Assert.NotEqual(Png(box), Png(box, images: new() { ["bg"] = Svg }));
    }

    [Theory]
    [InlineData("")]
    [InlineData("404 Not Found")]
    [InlineData("GIF89a\0\0\0\0")]
    [InlineData("\u0089PNG\r\n\u001a\ncorrupt")]
    public void Malformed_images_throw_and_the_next_render_works(string data)
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => Png(Image("broken"), images: new() { ["broken"] = Encoding.Latin1.GetBytes(data) }));
        Assert.Contains("'broken'", error.Message);
        Assert.Equal((64, 64), Size(Png(Text(1))));
    }

    [Fact]
    public void A_malformed_svg_is_not_drawn()
        => Assert.Equal(Png(Image("missing")), Png(Image("broken"), images: new() { ["broken"] = Encoding.UTF8.GetBytes("<svg garbage") }));

    [Fact]
    public void A_font_can_load_again_but_not_truncated()
    {
        var font = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "font.ttf"));
        Takumi.LoadFont(font);
        Assert.Throws<InvalidOperationException>(() => Takumi.LoadFont(font.AsSpan(0, 100)));
    }

    [Fact]
    public void Too_large_an_output_throws()
        => Assert.Throws<InvalidOperationException>(() => Png(Text(1), 20000, 20000));

    [Fact]
    public void Concurrent_renders_match_serial_ones()
    {
        var serial = Enumerable.Range(0, 16).Select(i => Png(Text(i), 400, 100)).ToArray();
        var concurrent = new byte[128][];
        Parallel.For(0, concurrent.Length, i => concurrent[i] = Png(Text(i % 16), 400, 100));

        Assert.Equal(16, serial.Select(Convert.ToBase64String).Distinct().Count());
        Assert.All(concurrent, (png, i) => Assert.Equal(serial[i % 16], png));
    }

    [Fact]
    public void Concurrent_failures_keep_their_own_message()
        => Parallel.For(0, 5000, i =>
        {
            var error = Assert.Throws<InvalidOperationException>(() => Png(Image("a"), images: new() { [$"broken-{i}"] = [1, 2, 3] }));
            Assert.Contains($"'broken-{i}'", error.Message);
        });

    [Fact]
    public void Fonts_can_load_during_renders()
    {
        var font = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "font.ttf"));
        Parallel.For(0, 400, i =>
        {
            if (i % 4 == 0) Takumi.LoadFont(font);
            else Png(new TextNode { Text = $"Hello {i}" });
        });
    }
}
