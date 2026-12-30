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

    static readonly Fonts Fonts = LoadFonts();

    static Fonts LoadFonts()
    {
        var fonts = new Fonts();
        fonts.Register(new FontResource(File.ReadAllBytes(FontPath)));
        return fonts;
    }

    static readonly ImageSource SvgImage = ImageSource.FromBytes(Svg);

    static RenderOptions Options(Node node, int? width = 64, int? height = 64)
        => new() { Viewport = new Viewport(width, height), Fonts = Fonts, Node = node };

    static byte[] Draw(RenderOptions options) => Takumi.Render(options).IntoRaw();

    static byte[] Draw(Node node, int? width = 64, int? height = 64) => Draw(Options(node, width, height));

    static byte[] DrawCss(Node node, string css)
    {
        var options = Options(node);
        options.Stylesheet = StyleSheet.Parse(css);
        return Draw(options);
    }

    static byte[] DrawImages(Node node, params string[] keys)
    {
        var options = Options(node);
        options.Images = keys.ToDictionary(key => key, _ => SvgImage);
        return Draw(options);
    }

    static byte[] Encode(Bitmap image, OutputFormat format)
    {
        using var stream = new MemoryStream();
        Takumi.WriteImage(image, stream, format);
        return stream.ToArray();
    }

    static Node Box(Style style) => Node.Container([]).WithStyle(style);

    static Node Image(string src) => Node.Image((src, 64, 64));

    static Node Text(int i) => Node.Text($"concurrent render {i}")
        .WithStyle(new Style { Color = "#111827", BackgroundColor = $"rgb({i * 8}, {255 - i * 8}, 128)", FontSize = 32 });

    static string Error(Action action) => Assert.Throws<InvalidOperationException>(action).Message;

    public static TheoryData<OutputFormat, string, string> Formats => new()
    {
        { OutputFormat.Png, "89504E47", "image/png" },
        { OutputFormat.Jpeg(new Quality()), "FFD8FF", "image/jpeg" },
        { OutputFormat.WebP(new Quality()), "52494646", "image/webp" },
        { OutputFormat.WebPLossless, "52494646", "image/webp" },
        { OutputFormat.Ico, "00000100", "image/x-icon" }
    };

    [Theory, MemberData(nameof(Formats), DisableDiscoveryEnumeration = true)]
    public void Encodes_each_format(OutputFormat format, string magic, string contentType)
    {
        Assert.StartsWith(magic, Convert.ToHexString(Encode(Takumi.Render(Options(Text(1))), format)));
        Assert.Equal(contentType, format.ContentType());
    }

    [Fact]
    public void Quality_changes_the_size()
    {
        var image = Takumi.Render(Options(Text(1), 400, 100));
        foreach (var format in new[] { OutputFormat.Jpeg, OutputFormat.WebP })
            Assert.True(Encode(image, format(new Quality(1))).Length < Encode(image, format(new Quality(100))).Length);
        Assert.Equal(75, new Quality().Get());
        Assert.Equal(100, new Quality(200).Get());
    }

    [Fact]
    public void A_bitmap_crops_and_checks_its_size()
    {
        byte[] pixels = [.. Enumerable.Range(0, 3 * 2 * 4).Select(i => (byte)i)];
        var image = Bitmap.FromRaw(3, 2, pixels)!;
        Assert.Equal(pixels, image.AsRaw().ToArray());
        Assert.Equal([16, 17, 18, 19, 20, 21, 22, 23], image.Crop(1, 1, 2, 1)!.IntoRaw());
        Assert.Null(image.Crop(2, 0, 2, 1));
        Assert.Null(image.Crop(0, 0, 0, 1));
        Assert.Null(image.Crop(1, 0, int.MaxValue, 1));
        Assert.Null(Bitmap.FromRaw(3, 3, pixels));
        Assert.Null(Bitmap.FromRaw(-3, -2, pixels));
    }

    [Fact]
    public void Sizes_the_output()
    {
        (int, int) Size(Viewport viewport)
        {
            var node = Box(new Style { Width = 30, Height = 20, BackgroundColor = "red" });
            var image = Takumi.Render(new RenderOptions { Viewport = viewport, Fonts = Fonts, Node = node });
            return (image.Width, image.Height);
        }

        Assert.Equal((400, 100), Size(new Viewport(400, 100)));
        Assert.Equal((30, 20), Size(new Viewport(null, null)));
        Assert.Equal((60, 40), Size(new Viewport(null, null) { DevicePixelRatio = 2 }));
    }

    [Fact]
    public void Font_size_sets_the_rem_unit()
    {
        var options = Options(Box(new Style { Width = "2rem", Height = "1rem" }), null, null);
        options.Viewport.FontSize = 10;
        Assert.Equal(20, Takumi.Render(options).Width);
    }

    [Fact]
    public void Draws_text()
        => Assert.NotEqual(Draw(Node.Text("")), Draw(Node.Text("Hé \"日本\" 😀")));

    [Fact]
    public void Tailwind_and_style_draw_the_same()
        => Assert.Equal(
            Draw(Box(new Style { Width = 16, Height = 16, BackgroundColor = "#ffffff" })),
            Draw(Node.Container([]).WithTw("w-4 h-4 bg-white")));

    [Fact]
    public void A_with_method_leaves_the_first_node_as_it_was()
    {
        var node = Box(new Style { Width = 64, Height = 64 });
        var plain = Draw(node);
        Assert.NotEqual(plain, Draw(node.WithTw("bg-white")));
        Assert.Equal(plain, Draw(node));
    }

    [Fact]
    public void Longhand_wins_over_shorthand()
    {
        byte[] Padded(Style style)
        {
            style.Display = "flex";
            style.BackgroundColor = "blue";
            return Draw(Node.Container([Box(new Style { Width = 8, Height = 8, BackgroundColor = "red" })]).WithStyle(style));
        }

        Assert.Equal(
            Padded(new Style { PaddingTop = 0, PaddingRight = 20, PaddingBottom = 20, PaddingLeft = 20 }),
            Padded(new Style { PaddingTop = 0, Padding = 20 }));
    }

    [Fact]
    public void An_invalid_value_drops_only_its_declaration()
        => Assert.Equal(
            Draw(Box(new Style { Width = 8, Height = 8, BackgroundColor = "red" })),
            Draw(Box(new Style { Width = 8, Height = 8, BackgroundColor = "red", JustifyContent = 123, Color = "notacolor" })));

    [Fact]
    public void Inline_text_can_hold_a_nested_flex_container()
        => Draw(Node.Container([
            Node.Container([Node.Text("Deployed"), Node.Container([Text(1), Text(2)]).WithTw("flex gap-1 ml-2")])
        ]).WithTw("flex w-full h-full p-10"), 1200, 630);

    [Fact]
    public void Each_kind_of_image_source_draws_the_same()
    {
        var fromKey = DrawImages(Image("test://image"), "test://image");
        Assert.Equal(Draw(Image("data:image/svg+xml;base64," + Convert.ToBase64String(Svg))), fromKey);
        Assert.Equal(Draw(Node.Image(Svg)), fromKey);
        Assert.Equal(Draw(Node.Image(SvgImage)), fromKey);
        Assert.NotEqual(Draw(Image("test://missing")), fromKey);
        Assert.Equal((64, 64), SvgImage.Dimensions());
    }

    [Fact]
    public void Rgba_pixels_draw_without_decoding()
    {
        var red = new RgbaImage([.. Enumerable.Repeat(new byte[] { 255, 0, 0, 255 }, 64 * 64).SelectMany(pixel => pixel)], 64, 64, premultiplied: false);
        // The second image proves that each node gets its own source.
        var node = Node.Container([Node.Image(new ImageData(ImageSourceInput.Rgba(red))), Node.Image(Svg)]).WithTw("flex");
        Assert.Equal(Solid("red"), Draw(node));
        Assert.Contains("size", Error(() => new RgbaImage([1, 2, 3], 1, 1, false)));
    }

    [Fact]
    public void Css_url_uses_the_image()
    {
        var box = Box(new Style { Width = 64, Height = 64, BackgroundImage = "url(bg)" });
        Assert.NotEqual(Draw(box), DrawImages(box, "bg"));
        Assert.Equal(["a", "bg"], Node.Container([box, Image("a")]).ImageUrls().Order());
    }

    [Theory]
    [InlineData("")]
    [InlineData("404 Not Found")]
    [InlineData("GIF89a\0\0\0\0")]
    [InlineData("\u0089PNG\r\n\u001a\ncorrupt")]
    public void Malformed_images_throw_and_the_next_render_works(string data)
    {
        Assert.NotEmpty(Error(() => ImageSource.FromBytes(Encoding.Latin1.GetBytes(data))));
        Assert.NotEmpty(Draw(Text(1)));
    }

    [Fact]
    public void A_font_can_register_again_but_not_truncated()
    {
        using var fonts = new Fonts();
        var font = File.ReadAllBytes(FontPath);
        fonts.Register(new FontResource(font));
        fonts.Register(new FontResource(font));
        Assert.NotEmpty(Error(() => fonts.Register(new FontResource(font[..100]))));
        Assert.NotEmpty(Error(() => fonts.Register(new FontResource([]))));
        Assert.Contains("'sideways'", Error(() => fonts.Register(new FontResource(font).OverrideInfo(new FontOverride { Style = "sideways" }))));
    }

    [Fact]
    public void Too_large_an_output_throws()
        => Assert.NotEmpty(Error(() => Draw(Text(1), 20000, 20000)));

    [Fact]
    public void Concurrent_renders_match_serial_ones()
    {
        var serial = Enumerable.Range(0, 16).Select(i => Draw(Text(i), 400, 100)).ToArray();
        var concurrent = new byte[128][];
        Parallel.For(0, concurrent.Length, i => concurrent[i] = Draw(Text(i % 16), 400, 100));

        Assert.Equal(16, serial.Select(Convert.ToBase64String).Distinct().Count());
        Assert.All(concurrent, (pixels, i) => Assert.Equal(serial[i % 16], pixels));
    }

    [Fact]
    public void Concurrent_failures_keep_their_own_message()
        => Parallel.For(0, 5000, i =>
        {
            using var fonts = new Fonts();
            Assert.Contains($"'style-{i}'", Error(() => fonts.Register(new FontResource([]).OverrideInfo(new FontOverride { Style = $"style-{i}" }))));
        });

    [Fact]
    public void Fonts_can_register_during_renders()
    {
        using var fonts = new Fonts();
        var font = File.ReadAllBytes(FontPath);
        Parallel.For(0, 400, i =>
        {
            if (i % 4 == 0) fonts.Register(new FontResource(font));
            else Takumi.Render(new RenderOptions { Viewport = new Viewport(64, 64), Fonts = fonts, Node = Node.Text($"Hello {i}") });
        });
    }

    [Fact]
    public void A_disposed_object_throws_and_disposal_during_renders_is_safe()
    {
        Parallel.For(0, 200, i =>
        {
            var fonts = new Fonts();
            var options = new RenderOptions { Viewport = new Viewport(64, 64), Fonts = fonts, Node = Node.Text("Hello") };
            var dispose = Task.Run(fonts.Dispose, TestContext.Current.CancellationToken);
            try { Takumi.Render(options); }
            catch (ObjectDisposedException) { }
            dispose.Wait(TestContext.Current.CancellationToken);
            Assert.Throws<ObjectDisposedException>(() => Takumi.Render(options));
        });
    }

    static readonly Node Square = Box(new Style { Width = 64, Height = 64 }).WithClassName("square");

    static byte[] Solid(string color) => Draw(Box(new Style { Width = 64, Height = 64, BackgroundColor = color }));

    [Fact]
    public void Css_matches_each_kind_of_selector()
    {
        var node = Square.WithTagName("main").WithClassName("a b").WithId("root").WithAttributes(new Dictionary<string, string> { ["data-x"] = "1" });
        foreach (var selector in new[] { "main", ".b", "#root", "[data-x='1']" })
            Assert.Equal(Solid("red"), DrawCss(node, $"{selector} {{ background: red }}"));
        Assert.NotEqual(Solid("red"), DrawCss(node, ".c { background: red }"));
    }

    [Fact]
    public void Only_a_strict_stylesheet_rejects_invalid_css()
    {
        const string css = ".square { background: red } }} .square { width: 64px }";
        Assert.NotEmpty(Error(() => StyleSheet.Parse(css)));
        Assert.NotEmpty(Error(() => StyleSheet.ParseList([".a { color: red }", css])));
        var options = Options(Square);
        options.Stylesheet = StyleSheet.ParseLoosy(css);
        Assert.Equal(Solid("red"), Draw(options));
        options.Stylesheet = StyleSheet.ParseListLoosy([".square { background: blue }", css]);
        Assert.Equal(Solid("red"), Draw(options));
    }

    [Fact]
    public void Color_scheme_picks_the_media_query()
    {
        var options = Options(Square);
        options.Stylesheet = StyleSheet.Parse(".square { background: red } @media (prefers-color-scheme: dark) { .square { background: blue } }");
        Assert.Equal(Solid("red"), Draw(options));
        options.Viewport.ColorScheme = ColorScheme.Dark;
        Assert.Equal(Solid("blue"), Draw(options));
    }

    [Fact]
    public void Time_ms_moves_a_css_animation()
    {
        var options = Options(Node.Container([Node.Container([]).WithClassName("bar")]).WithTw("flex"));
        options.Stylesheet = StyleSheet.Parse("@keyframes k { from { width: 0px } to { width: 64px } } .bar { height: 64px; background: red; animation: k 1s linear both }");
        options.TimeMs = 500;
        Assert.Equal(Draw(Box(new Style { Width = 32, Height = 64, BackgroundColor = "red" })), Draw(options));
    }

    [Fact]
    public void Grapheme_images_replace_an_emoji()
    {
        var options = Options(Node.Text("😀").WithStyle(new Style { FontSize = 40 }));
        var without = Draw(options);
        options.GraphemeImages = new Dictionary<string, string> { ["😀"] = "emoji" };
        options.Images = new Dictionary<string, ImageSource> { ["emoji"] = SvgImage };
        Assert.NotEqual(without, Draw(options));
    }

    [Fact]
    public void Font_families_pick_the_built_in_font()
    {
        var options = Options(Text(1));
        var registered = Draw(options);
        options.FontFamilies = ["Geist"];
        Assert.NotEqual(registered, Draw(options));
    }

    [Fact]
    public void Lang_reaches_css_and_must_be_valid()
    {
        var node = Square.WithLang("ja").WithDir(Direction.Rtl);
        Assert.Equal(Solid("red"), DrawCss(node, ":lang(ja) { background: red }"));
        var options = Options(node);
        options.Lang = "not a language";
        Assert.NotEmpty(Error(() => Draw(options)));
    }

    [Fact]
    public void Dithering_and_debug_borders_change_the_output()
    {
        var options = Options(Box(new Style { Width = 64, Height = 64, BackgroundImage = "linear-gradient(37deg, #101010, #131313)" }));
        var plain = Draw(options);
        options.Dithering = DitheringAlgorithm.OrderedBayer;
        var dithered = Draw(options);
        Assert.NotEqual(plain, dithered);
        options.DrawDebugBorder = true;
        Assert.NotEqual(dithered, Draw(options));
    }

    [Fact]
    public void A_preset_is_weaker_than_css()
        => Assert.Equal(Solid("red"), DrawCss(Square.WithPreset(new Style { BackgroundColor = "blue" }), ".square { background: red }"));

    [Fact]
    public void Renders_an_svg_document()
    {
        SvgOptions options = new() { Viewport = new Viewport(64, 64), Fonts = Fonts, Node = Square };
        var plain = Takumi.RenderSvg(options);
        Assert.StartsWith("<svg", plain);
        options.Stylesheet = StyleSheet.Parse(".square { background: #ff0000 }");
        Assert.NotEqual(plain, Takumi.RenderSvg(options));
    }

    [Fact]
    public void Measures_children_and_text()
    {
        var root = Takumi.Measure(Options(
            Node.Container([Box(new Style { Width = 50, Height = 20 }), Box(new Style { Width = 30, Height = 20 }), Node.Text("Hello")])
                .WithStyle(new Style { Display = "flex", Width = 200, Height = 100 }), null, null));
        Assert.Equal((200, 100), (root.Width, root.Height));
        Assert.Equal((30, 20), (root.Children[1].Width, root.Children[1].Height));
        Assert.Equal([1, 0, 0, 1, 50, 0], root.Children[1].Transform);
        Assert.Equal("Hello", string.Concat(root.Children[2].Runs.Select(run => run.Text)));
    }

    static SequentialScene Scene(string color) => new()
    {
        Options = Options(Box(new Style { Width = 64, Height = 64, BackgroundColor = color })),
        DurationMs = 200
    };

    static byte[] Animate(int fps, AnimationFormat format, params SequentialScene[] scenes)
    {
        using var stream = new MemoryStream();
        Takumi.WriteAnimation(scenes, fps, format, stream);
        return stream.ToArray();
    }

    [Fact]
    public void Writes_each_animation_format()
    {
        var frames = Takumi.RenderAnimation([Scene("red"), Scene("blue")], 10);
        Assert.Equal(400, frames.Sum(frame => frame.DurationMs));
        Assert.Equal(Solid("red"), frames[0].Image.IntoRaw());
        Assert.Equal(Solid("blue"), frames[^1].Image.IntoRaw());

        void Check(AnimationFormat format, int maxFps, string magic, string marker, Action<Stream> writeFrames)
        {
            using var stream = new MemoryStream();
            writeFrames(stream);
            foreach (var bytes in new[] { Animate(10, format, Scene("red"), Scene("blue")), stream.ToArray() })
            {
                Assert.StartsWith(magic, Convert.ToHexString(bytes));
                Assert.Contains(marker, Encoding.Latin1.GetString(bytes));
            }
            Assert.Equal(maxFps, format.MaxFps());
        }

        Check(AnimationFormat.WebP(new()), 90, "52494646", "ANIM", stream => Takumi.WriteAnimatedWebp(frames, stream, new()));
        Check(AnimationFormat.Apng(new()), 90, "89504E47", "acTL", stream => Takumi.WriteAnimatedPng(frames, stream, new()));
        Check(AnimationFormat.Gif(new()), 50, "47494638", "NETSCAPE", stream => Takumi.WriteAnimatedGif(frames, stream, new()));
    }

    [Fact]
    public void Animation_options_reach_the_encoder()
    {
        byte[] WebP(AnimatedWebpOptions options) => Animate(10, AnimationFormat.WebP(options), Scene("red"), Scene("blue"));
        var plain = WebP(new());
        foreach (var options in new AnimatedWebpOptions[] { new() { Lossless = true }, new() { LoopCount = 3 }, new() { Blend = false }, new() { Dispose = true } })
            Assert.NotEqual(plain, WebP(options));
        Assert.NotEmpty(WebP(new() { Quality = 255, Speed = 255 }));
    }

    [Fact]
    public void An_animation_needs_scenes_and_a_valid_fps()
    {
        var webP = AnimationFormat.WebP(new());
        Assert.Contains("frame", Error(() => Animate(10, webP)));
        Assert.NotEmpty(Error(() => Animate(0, webP, Scene("red"))));
        Assert.NotEmpty(Error(() => Animate(1000, webP, Scene("red"))));
        foreach (var write in new Action<IReadOnlyList<AnimationFrame>>[]
        {
            frames => Takumi.WriteAnimatedWebp(frames, Stream.Null, new()),
            frames => Takumi.WriteAnimatedPng(frames, Stream.Null, new()),
        })
            Assert.NotEmpty(Error(() => write([])));
    }

    [Fact]
    public void Nodes_can_nest_64_levels()
    {
        Node Nest(int depth) => depth == 1 ? Node.Text("deep") : Node.Container([Nest(depth - 1)]);
        Assert.NotEqual(Draw(Node.Container([])), Draw(Nest(64)));
        Assert.NotEmpty(Animate(10, AnimationFormat.Apng(new()), new SequentialScene { Options = Options(Nest(64)), DurationMs = 100 }));
        Assert.Contains("recursion limit", Error(() => Draw(Nest(65))));
    }

    [Fact]
    public void A_font_can_register_under_another_name_and_unregister()
    {
        using var fonts = new Fonts();
        byte[] InFamily(string name) => Takumi.Render(new RenderOptions
        {
            Viewport = new Viewport(256, 64),
            Fonts = fonts,
            Node = Node.Text("mono 0O1lI").WithStyle(new Style { FontFamily = name, FontSize = 32 })
        }).IntoRaw();
        FontResource Font() => new(File.ReadAllBytes(FontPath));

        var builtIn = InFamily("Custom");
        var family = Assert.Single(fonts.Register(Font().OverrideInfo(new FontOverride { FamilyName = "Custom", Weight = 700, Style = "italic" })));
        Assert.Equal("custom", family.Name, ignoreCase: true);
        Assert.All(family.Faces, face => Assert.Equal((700f, "italic"), (face.Weight, face.Style)));
        var custom = InFamily("Custom");
        Assert.NotEqual(builtIn, custom);

        Assert.True(fonts.UnregisterFamily(family.Name));
        Assert.False(fonts.UnregisterFamily(family.Name));
        Assert.Equal(builtIn, InFamily("Custom"));

        fonts.Register(Font().GenericFamily(GenericFamily.Monospace).UnicodeRange([new UnicodeRange('0', '9')]));
        var digits = InFamily("monospace");
        Assert.NotEqual(builtIn, digits);
        fonts.Register(Font().GenericFamily(GenericFamily.Monospace));
        Assert.NotEqual(digits, InFamily("monospace"));
    }

    [Fact]
    public void Every_generic_family_registers()
    {
        using var fonts = new Fonts();
        foreach (var property in typeof(GenericFamily).GetProperties().Where(property => property.PropertyType == typeof(GenericFamily)))
            fonts.Register(new FontResource(File.ReadAllBytes(FontPath)).GenericFamily((GenericFamily)property.GetValue(null)!));
    }

    [Fact]
    public void System_fonts_replace_the_built_in_font()
    {
        using var empty = Fonts.WithSystemFonts([]);
        using var system = Fonts.WithSystemFonts([new FontResource(File.ReadAllBytes(FontPath))]);
        using var builtIn = new Fonts();
        RenderOptions Options(Fonts fonts) => new() { Viewport = new Viewport(64, 64), Fonts = fonts, Node = Node.Text("ab𒀀") };
        var drawn = new[] { empty, system, builtIn }.Select(fonts => Convert.ToBase64String(Draw(Options(fonts))));
        Assert.Equal(3, drawn.Distinct().Count());
        Assert.Equal([new Rune(0x12000)], Takumi.UncoveredCharacters(Options(system)));
    }

    [Fact]
    public void Font_face_files_load_by_url()
    {
        using var fonts = new Fonts();
        RenderOptions options = new()
        {
            Viewport = new Viewport(64, 64),
            Fonts = fonts,
            Node = Node.Text("abc").WithStyle(new Style { FontFamily = "Web" }),
            Stylesheet = StyleSheet.Parse("@font-face { font-family: Web; src: url(web.ttf) }")
        };
        var builtIn = Draw(options);
        Assert.Equal(["web.ttf"], Takumi.Needs(options).FontFiles);
        Assert.NotEmpty(Error(() => fonts.LoadFontFile("web.ttf", [1, 2, 3])));
        fonts.LoadFontFile("web.ttf", File.ReadAllBytes(FontPath));
        Assert.Empty(Takumi.Needs(options).FontFiles);
        Assert.Equal(["web.ttf"], Takumi.Needs(options).LoadedFontFiles);
        Assert.NotEqual(builtIn, Draw(options));
    }

    [Fact]
    public void A_cache_counts_its_hits()
    {
        using var cache = new Cache();
        using var off = new Cache(new CacheOptions { MaxBytes = 0, Images = ImageCacheMode.None });
        foreach (var each in new[] { cache, off })
        {
            var options = Options(Image("a"));
            options.Cache = each;
            options.Stylesheet = each.ParseStylesheet([".a { color: red }", "}} broken"]);
            options.Images = new Dictionary<string, ImageSource> { ["a"] = each.DecodeImage(Svg, ImageCacheMode.Auto) };
            each.DecodeImage(Svg, ImageCacheMode.Auto);
            Assert.Equal(DrawImages(Image("a"), "a"), Draw(options));
        }
        Assert.True(cache.Stats().Images.Hits > 0);
        Assert.True(cache.Stats().Memory.Current > 0);
        Assert.Equal(0, off.Stats().Memory.Current);
        using var shared = Cache.Shared();
        Assert.True(shared.Stats().Memory.High > 0);
    }

    [Fact]
    public void Needs_reports_what_a_render_leaves_out()
    {
        var options = Options(
            Node.Container([Node.Text("a𒀀 𒀀👨‍👩‍👧"), Image("logo.png"), Image("data:image/svg+xml;base64," + Convert.ToBase64String(Svg))])
                .WithStyle(new Style { Color = "notacolor", FontFamily = "Missing, sans-serif" }));
        options.Stylesheet = StyleSheet.ParseLoosy(".a { colr: red } .b { width: wide } @unknown x { }");
        var needs = Takumi.Needs(options);

        Assert.Equal(["logo.png"], needs.Images);
        Assert.Equal(["𒀀", "👨", "👩", "👧"], needs.MissingCharacters.Where(c => c.Value != 0x200D).Select(c => c.ToString()));
        Assert.Equal([new Fallback.Text("𒀀"), new Fallback.Emoji("👨‍👩‍👧")], needs.Fallbacks);
        Assert.Equal(["Missing"], needs.UnresolvedFamilies);
        Assert.Equal(
            [
                ("colr", IgnoredReason.UnknownProperty, DeclarationOrigin.StyleSheet), ("width", IgnoredReason.InvalidValue, DeclarationOrigin.StyleSheet),
                ("@unknown", IgnoredReason.UnknownAtRule, DeclarationOrigin.StyleSheet), ("color", IgnoredReason.InvalidValue, DeclarationOrigin.StyleObject)
            ],
            needs.IgnoredDeclarations.Select(d => (d.Property, d.Reason, d.Origin)));
    }

    [Fact]
    public void Needs_is_empty_when_nothing_is_missing()
    {
        var needs = Takumi.Needs(Options(Node.Text("Hello").WithTw("text-xl")));
        Assert.Empty(needs.Images);
        Assert.Empty(needs.FontFiles);
        Assert.Empty(needs.MissingCharacters);
        Assert.Empty(needs.Fallbacks);
        Assert.Empty(needs.UnresolvedFamilies);
        Assert.Empty(needs.IgnoredDeclarations);
    }
}
