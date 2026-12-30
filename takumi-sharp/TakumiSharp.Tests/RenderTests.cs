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

    static readonly string FontPath = Path.Combine(AppContext.BaseDirectory, "font.ttf");

    static RenderTests() => Takumi.LoadFont(FontPath);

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
        var font = File.ReadAllBytes(FontPath);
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
        var font = File.ReadAllBytes(FontPath);
        Parallel.For(0, 400, i =>
        {
            if (i % 4 == 0) Takumi.LoadFont(font);
            else Png(new TextNode { Text = $"Hello {i}" });
        });
    }

    static RenderOptions Options(params string[] css) => new() { Width = 64, Height = 64, Format = ImageFormat.Png, Css = css };

    static readonly ContainerNode Square = new() { ClassName = "square", Style = new Style { Width = 64, Height = 64 } };

    static byte[] Solid(string color) => Png(Box(new Style { Width = 64, Height = 64, BackgroundColor = color }));

    [Fact]
    public void Css_matches_each_kind_of_selector()
    {
        var node = new ContainerNode
        {
            TagName = "main", ClassName = "a b", Id = "root", Attributes = new() { ["data-x"] = "1" },
            Style = new Style { Width = 64, Height = 64 }
        };
        foreach (var selector in new[] { "main", ".b", "#root", "[data-x='1']" })
            Assert.Equal(Solid("red"), Takumi.Render(node, Options($"{selector} {{ background: red }}")));
        Assert.NotEqual(Solid("red"), Takumi.Render(node, Options(".c { background: red }")));
    }

    [Fact]
    public void Color_scheme_picks_the_media_query()
    {
        var options = Options(".square { background: red } @media (prefers-color-scheme: dark) { .square { background: blue } }");
        Assert.Equal(Solid("red"), Takumi.Render(Square, options));
        options.ColorScheme = ColorScheme.Dark;
        Assert.Equal(Solid("blue"), Takumi.Render(Square, options));
    }

    [Fact]
    public void Time_ms_moves_a_css_animation()
    {
        var options = Options("@keyframes k { from { width: 0px } to { width: 64px } } .bar { height: 64px; background: red; animation: k 1s linear both }");
        var bar = new ContainerNode { Tw = "flex", Children = [new ContainerNode { ClassName = "bar" }] };
        options.TimeMs = 500;
        Assert.Equal(Png(Box(new Style { Width = 32, Height = 64, BackgroundColor = "red" })), Takumi.Render(bar, options));
    }

    [Fact]
    public void Grapheme_images_replace_an_emoji()
    {
        var options = Options();
        var text = new TextNode { Text = "😀", Style = new Style { FontSize = 40 } };
        var without = Takumi.Render(text, options);
        options.GraphemeImages = new Dictionary<string, string> { ["😀"] = "emoji" };
        options.Images = new Dictionary<string, byte[]> { ["emoji"] = Svg };
        Assert.NotEqual(without, Takumi.Render(text, options));
    }

    [Fact]
    public void Font_families_pick_the_built_in_font()
    {
        var options = Options();
        var loaded = Takumi.Render(Text(1), options);
        options.FontFamilies = ["Geist"];
        Assert.NotEqual(loaded, Takumi.Render(Text(1), options));
    }

    [Fact]
    public void Lang_reaches_css_and_must_be_valid()
    {
        var options = Options(":lang(ja) { background: red }");
        var node = new ContainerNode { Lang = "ja", Style = new Style { Width = 64, Height = 64 } };
        Assert.Equal(Solid("red"), Takumi.Render(node, options));
        options.Lang = "not a language";
        Assert.Throws<InvalidOperationException>(() => Takumi.Render(node, options));
    }

    [Fact]
    public void Dithering_debug_borders_and_lossless_change_the_output()
    {
        var node = new ContainerNode { Style = new Style { Width = 64, Height = 64, BackgroundImage = "linear-gradient(37deg, #101010, #131313)" } };
        var plain = Takumi.Render(node, Options());
        Assert.NotEqual(plain, Takumi.Render(node, new RenderOptions { Width = 64, Height = 64, Format = ImageFormat.Png, Dithering = Dithering.OrderedBayer }));
        Assert.NotEqual(plain, Takumi.Render(node, new RenderOptions { Width = 64, Height = 64, Format = ImageFormat.Png, DrawDebugBorder = true }));
        Assert.Equal(
            Takumi.Render(node, new RenderOptions { Width = 64, Height = 64 }),
            Takumi.Render(node, new RenderOptions { Width = 64, Height = 64, Quality = 1, Lossless = true }));
    }

    [Fact]
    public void Renders_an_svg_document()
    {
        var svg = Takumi.RenderSvg(Square, Options(".square { background: #ff0000 }"));
        Assert.StartsWith("<svg", svg);
        Assert.Contains("64", svg);
        Assert.NotEqual(svg, Takumi.RenderSvg(Square));
    }

    [Fact]
    public void Measures_children_and_text()
    {
        var root = Takumi.Measure(new ContainerNode
        {
            Style = new Style { Display = "flex", Width = 200, Height = 100 },
            Children = [Box(new Style { Width = 50, Height = 20 }), Box(new Style { Width = 30, Height = 20 }), new TextNode { Text = "Hello" }]
        });
        Assert.Equal((200, 100), (root.Width, root.Height));
        Assert.Equal((30, 20), (root.Children[1].Width, root.Children[1].Height));
        Assert.Equal([1, 0, 0, 1, 50, 0], root.Children[1].Transform);
        Assert.Equal("Hello", string.Concat(root.Children[2].Runs.Select(run => run.Text)));
    }

    [Theory]
    [InlineData(AnimationFormat.WebP, "52494646", "ANIM")]
    [InlineData(AnimationFormat.Apng, "89504E47", "acTL")]
    [InlineData(AnimationFormat.Gif, "47494638", "NETSCAPE")]
    public void Renders_an_animation(AnimationFormat format, string magic, string marker)
    {
        AnimationScene Scene(string color) => new(Box(new Style { Width = 64, Height = 64, BackgroundColor = color }), 200);
        var bytes = Takumi.RenderAnimation([Scene("red"), Scene("blue")], new AnimationOptions { Width = 64, Height = 64, Fps = 10, Format = format });
        Assert.StartsWith(magic, Convert.ToHexString(bytes));
        Assert.Contains(marker, Encoding.Latin1.GetString(bytes));
    }

    [Fact]
    public void An_animation_needs_scenes_and_a_valid_fps()
    {
        AnimationScene[] scenes = [new(Square, 200)];
        void Render(AnimationScene[] scenes, int fps)
            => Takumi.RenderAnimation(scenes, new AnimationOptions { Width = 64, Height = 64, Fps = fps });
        Render(scenes, 10);
        Assert.Contains("scene", Assert.Throws<InvalidOperationException>(() => Render([], 10)).Message);
        Assert.Contains("fps", Assert.Throws<InvalidOperationException>(() => Render(scenes, 0)).Message);
        Assert.Throws<InvalidOperationException>(() => Render(scenes, 1000));
    }

    [Fact]
    public void Nodes_can_nest_64_levels()
    {
        NodeKind Nest(int depth) => depth == 1 ? new TextNode { Text = "deep" } : new ContainerNode { Children = [Nest(depth - 1)] };
        Assert.NotEqual(Png(new ContainerNode()), Png(Nest(64)));
        Assert.Equal(64, Size(Takumi.RenderAnimation([new(Nest(64), 100)], new AnimationOptions { Width = 64, Height = 64, Fps = 10, Format = AnimationFormat.Apng })).Width);
        Assert.Contains("recursion limit", Assert.Throws<InvalidOperationException>(() => Png(Nest(65))).Message);
    }

    static byte[] InFamily(string family)
        => Png(new TextNode { Text = "mono 0O1lI", Style = new Style { FontFamily = family, FontSize = 32 } }, 256);

    [Fact]
    public void A_font_can_load_under_another_name_and_unregister()
    {
        var unknown = InFamily("Unknown");
        try
        {
            Takumi.ClearFonts();
            var builtIn = InFamily("Custom");
            var family = Assert.Single(Takumi.LoadFont(FontPath, new FontOptions { Name = "Custom", Weight = 700, Style = "italic" }));
            Assert.Equal("custom", family.Name, ignoreCase: true);
            Assert.All(family.Faces, face => Assert.Equal((700f, "italic"), (face.Weight, face.Style)));
            Assert.NotEqual(builtIn, InFamily("Custom"));

            Assert.True(Takumi.UnregisterFont(family.Name));
            Assert.False(Takumi.UnregisterFont(family.Name));
            Assert.Equal(builtIn, InFamily("Custom"));
        }
        finally
        {
            Takumi.ClearFonts();
            Takumi.LoadFont(FontPath);
        }
        Assert.Equal(unknown, InFamily("Unknown"));
    }

    [Fact]
    public void A_font_that_cannot_load_throws()
    {
        Assert.Throws<FileNotFoundException>(() => Takumi.LoadFont("missing/font.ttf"));
        Assert.Throws<InvalidOperationException>(() => Takumi.LoadFont(default(ReadOnlySpan<byte>)));
        Assert.Contains("'sideways'", Assert.Throws<InvalidOperationException>(() => Takumi.LoadFont(FontPath, new FontOptions { Style = "sideways" })).Message);
    }

    [Fact]
    public void Needs_reports_what_a_render_leaves_out()
    {
        var needs = Takumi.Needs(new ContainerNode
        {
            Style = new Style { Color = "notacolor", FontFamily = "Missing, sans-serif" },
            Children = [new TextNode { Text = "a𒀀 𒀀👨‍👩‍👧" }, Image("logo.png"), Image("data:image/svg+xml;base64," + Convert.ToBase64String(Svg))]
        }, Options(".a { colr: red } .b { width: wide } @unknown x { }"));

        Assert.Equal(["logo.png"], needs.Images);
        Assert.Equal(["𒀀", "👨", "👩", "👧"], needs.MissingCharacters.Where(c => c != "\u200D"));
        Assert.Equal([new Fallback("text", "𒀀"), new Fallback("emoji", "👨‍👩‍👧")], needs.Fallbacks);
        Assert.Equal(["Missing"], needs.UnresolvedFamilies);
        Assert.Equal(
            [("colr", "unknown-property", "style-sheet"), ("width", "invalid-value", "style-sheet"), ("@unknown", "unknown-at-rule", "style-sheet"), ("color", "invalid-value", "style-object")],
            needs.IgnoredDeclarations.Select(d => (d.Property, d.Reason, d.Origin)));
    }

    [Fact]
    public void Needs_is_empty_when_nothing_is_missing()
    {
        var needs = Takumi.Needs(new TextNode { Text = "Hello", Tw = "text-xl" }, Options(".a { color: red }"));
        Assert.Empty(needs.Images);
        Assert.Empty(needs.MissingCharacters);
        Assert.Empty(needs.Fallbacks);
        Assert.Empty(needs.UnresolvedFamilies);
        Assert.Empty(needs.IgnoredDeclarations);
    }
}
