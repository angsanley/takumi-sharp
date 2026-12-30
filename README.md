# TakumiSharp

C# bindings for [Takumi](https://github.com/kane50613/takumi), a high-performance image rendering library powered by Rust. Build beautiful images programmatically using a component-based approach with Tailwind CSS-like styling.

## Installation

Install the NuGet packages:

```bash
dotnet add package TakumiSharp
dotnet add package TakumiSharp.Native
```

The API is the one of the [`takumi` Rust crate](https://docs.rs/takumi), with C# names. See [Differences from the Rust crate](#differences-from-the-rust-crate).

## Quick Start

```csharp
using TakumiSharp;
using TakumiSharp.Models;

// Create this once and use it for every render.
using var fonts = new Fonts();

var node = Node.Container([
    Node.Text("Hello World").WithTw("text-3xl")
]).WithTw("w-full h-full flex flex-col bg-white items-center justify-center");

Bitmap image = Takumi.Render(new RenderOptions {
    Viewport = new Viewport(1920, 1080),
    Fonts = fonts,
    Node = node
});

using var file = File.Create("output.png");
Takumi.WriteImage(image, file, OutputFormat.Png);
```

The other formats are `OutputFormat.Jpeg(new Quality(90))`, `OutputFormat.WebP(new Quality(90))`, `OutputFormat.WebPLossless` and `OutputFormat.Ico`.

## Fonts

Latin text works without a font file, because Geist is built in. Register your own fonts for other languages and styles:

```csharp
fonts.Register(new FontResource(File.ReadAllBytes("./font.ttf")));
fonts.Register(new FontResource(File.ReadAllBytes("./brand.ttf"))
    .OverrideInfo(new FontOverride { FamilyName = "Brand", Weight = 700 }));
```

`Register` returns the font families it registered, and `UnregisterFamily` removes one.

## Nodes

- `Node.Container` groups and lays out other nodes. It defaults to `display: inline` like CSS, so add `flex` or `grid` when you need it
- `Node.Text` draws text
- `Node.Image` draws an image from a data URI, a key of `Images`, or bytes

## Images

Takumi doesn't read files or fetch URLs. Load the bytes yourself and pass them in, keyed by the `src` of the node or the CSS `url()`:

```csharp
Takumi.Render(new RenderOptions {
    Viewport = new Viewport(200, 200),
    Fonts = fonts,
    Node = Node.Image(("logo.png", 200, 200)),
    Images = new Dictionary<string, ImageSource> {
        ["logo.png"] = ImageSource.FromBytes(File.ReadAllBytes("./logo.png"))
    }
});
```

`ImageSource.FromBytes` throws when the image is broken. You can use one `ImageSource` for many renders.

## Styling

Use Tailwind CSS classes with `WithTw`, or CSS properties with `WithStyle`:

```csharp
Node.Container([
    Node.Text("Tailwind").WithTw("text-white text-2xl font-bold"),
    Node.Text("Style").WithStyle(new Style { Color = "white", FontSize = 24 })
]).WithTw("flex flex-row gap-4 p-8 bg-linear-to-r from-blue-500 to-purple-500");
```

For selectors, media queries and keyframes, pass a stylesheet:

```csharp
Takumi.Render(new RenderOptions {
    Viewport = new Viewport(400, 100) { ColorScheme = ColorScheme.Dark },
    Fonts = fonts,
    Node = Node.Text("Hello").WithClassName("title"),
    Stylesheet = StyleSheet.Parse(".title { color: black } @media (prefers-color-scheme: dark) { .title { color: white } }")
});
```

`StyleSheet.Parse` throws when a rule is invalid, and `StyleSheet.ParseLoosy` drops the rule.

## SVG, layout and animation

```csharp
string svg = Takumi.RenderSvg(new SvgOptions { Viewport = new Viewport(1200, 630), Fonts = fonts, Node = node });

MeasuredNode layout = Takumi.Measure(options);

using var gif = File.Create("output.gif");
Takumi.WriteAnimation([
    new SequentialScene { Options = first, DurationMs = 1000 },
    new SequentialScene { Options = second, DurationMs = 1000 }
], fps: 30, AnimationFormat.Gif(new AnimatedGifOptions()), gif);
```

## Finding problems

Takumi ignores invalid CSS values and draws a box for a character that no font has. `Render` does not warn about these, so ask `Needs`:

```csharp
RenderNeeds needs = Takumi.Needs(options);

foreach (var css in needs.IgnoredDeclarations)
    Console.WriteLine($"{css.Property}: {css.Value} ({css.Reason})");
```

It also lists the `Images` to fetch, the `MissingCharacters`, the `Fallbacks` to draw with `GraphemeImages`, and the `UnresolvedFamilies`.

## Differences from the Rust crate

- Errors are exceptions, builders are object initializers, and `Write` is `Stream`
- Language tags, CSS values and font family lists are strings
- `Fonts`, `Cache`, `ImageSource`, `RgbaImage` and `StyleSheet` hold native memory. Dispose them, or the garbage collector frees them later
- `new Fonts()` has Geist built in, as the Node.js package does. `Fonts::default()` in Rust draws no text. For that, use `Fonts.WithSystemFonts([])`
- A node tree can be 64 levels deep, not 512
- HTML input, print layout and fonts that load on demand (`register_pending`) are not available

## Upgrading to 0.1.0

0.1.0 moves from Takumi 0.66 to 2.24, which follows CSS defaults more closely. Update `TakumiSharp` and `TakumiSharp.Native` together, and check your layouts for these:

- The API is now the one of the Rust crate. `Takumi.Render` takes `RenderOptions` and returns a `Bitmap`, which `Takumi.WriteImage` encodes
- `Takumi.LoadFont` is now `Fonts.Register`, on an object that you pass to each render
- `ContainerNode`, `TextNode` and `ImageNode` are now `Node.Container`, `Node.Text` and `Node.Image`
- `display` defaults to `inline`, not `flex`
- `border-style` defaults to `none`, so a border needs `BorderStyle = "solid"`. With a style and no width, it is 3px wide
- `transform-origin` and `object-position` default to the center, not the top left
- A negative `scale` mirrors the node instead of hiding it
- `position` defaults to `static`, so the parent of an absolutely positioned node needs `relative`
- Invalid or unsupported CSS values are ignored instead of throwing. `Takumi.Needs` lists them
- An output image can't be larger than 64 megapixels. With an auto `width` or `height`, `devicePixelRatio` counts toward that
- `ScaleX`, `ScaleY`, `TranslateX` and `TranslateY` are gone from `Style`, use `Scale` and `Translate`
- `ImageFormat` is now `OutputFormat`, without the formats that never worked

## License

MIT. `TakumiSharp.Native` embeds the [Geist](https://github.com/vercel/geist-font) font, under the [SIL Open Font License 1.1](takumi-native/assets/Geist-OFL.txt).
