# TakumiSharp

C# bindings for [Takumi](https://github.com/kane50613/takumi), a high-performance image rendering library powered by Rust. Build beautiful images programmatically using a component-based approach with Tailwind CSS-like styling.

## Installation

Install the NuGet packages:

```bash
dotnet add package TakumiSharp
dotnet add package TakumiSharp.Native
```

## Quick Start

```csharp
using TakumiSharp;
using TakumiSharp.Models;

var byteResult = Takumi.Render(
    node: new ContainerNode {
        Children = [
            new TextNode {
                Text = "Hello World",
                Tw = "text-3xl"
            }
        ],
        Tw = "w-full h-full flex flex-col bg-white items-center justify-center"
    },
    width: 1920,
    height: 1080,
    fontSize: 16,
    devicePixelRatio: 1,
    format: ImageFormat.Png
);

// save to file
File.WriteAllBytes("output.png", byteResult);
```

## Fonts

Latin text works without a font file, because Geist is built in. Load your own fonts for other languages and styles, once at startup:

```csharp
Takumi.LoadFont("./font.ttf");
Takumi.LoadFont("./brand.ttf", new FontOptions { Name = "Brand", Weight = 700 });
```

`LoadFont` returns the font families it loaded. `UnregisterFont` removes one, and `ClearFonts` removes all but Geist.

## Available Nodes

- **ContainerNode** - Groups and lays out child nodes. Defaults to `display: inline` like CSS, so add `flex` or `grid` when you need it
- **TextNode** - Renders text with customizable styling
- **ImageNode** - Displays an image from a data URI, inline SVG, or bytes passed to `Render`

## Images

Takumi doesn't read files or fetch URLs. Load the bytes yourself and pass them in, keyed by `Src`:

```csharp
Takumi.Render(
    node: new ImageNode { Src = "logo.png", Width = 200, Height = 200 },
    images: new Dictionary<string, byte[]> { ["logo.png"] = File.ReadAllBytes("./logo.png") },
    format: ImageFormat.Jpeg,
    quality: 90
);
```

`quality` goes from 0 to 100. By default JPEG uses 75 and WebP is lossless.

## Styling

TakumiSharp uses Tailwind CSS utility classes for styling. Apply styles using the `Tw` property on any node:

```csharp
new ContainerNode {
    Tw = "flex flex-row gap-4 p-8 bg-linear-to-r from-blue-500 to-purple-500",
    Children = [
        new TextNode { Text = "Styled Text", Tw = "text-white text-2xl font-bold" }
    ]
}
```

For selectors, media queries and keyframes, pass CSS through `RenderOptions`:

```csharp
Takumi.Render(
    new TextNode { Text = "Hello", ClassName = "title" },
    new RenderOptions {
        Css = [".title { color: black } @media (prefers-color-scheme: dark) { .title { color: white } }"],
        ColorScheme = ColorScheme.Dark
    }
);
```

`RenderOptions` also has `FontFamilies`, `Lang`, `GraphemeImages` for emoji, `TimeMs`, `Dithering`, `Lossless` and `DrawDebugBorder`.

## SVG, layout and animation

```csharp
string svg = Takumi.RenderSvg(node, new RenderOptions { Width = 1200, Height = 630 });

MeasuredNode layout = Takumi.Measure(node);

byte[] gif = Takumi.RenderAnimation(
    [new AnimationScene(first, DurationMs: 1000), new AnimationScene(second, DurationMs: 1000)],
    new AnimationOptions { Width = 1200, Height = 630, Fps = 30, Format = AnimationFormat.Gif }
);
```

## Finding problems

Takumi ignores invalid CSS and draws a box for a character that no font has. `Render` does not warn about these, so ask `Needs`:

```csharp
RenderNeeds needs = Takumi.Needs(node, options);

foreach (var css in needs.IgnoredDeclarations)
    Console.WriteLine($"{css.Property}: {css.Value} ({css.Reason})");
```

It also lists the `Images` to fetch, the `MissingCharacters`, the `Fallbacks` to draw with `GraphemeImages`, and the `UnresolvedFamilies`.

## Upgrading to 0.1.0

0.1.0 moves from Takumi 0.66 to 2.24, which follows CSS defaults more closely. Update `TakumiSharp` and `TakumiSharp.Native` together, and check your layouts for these:

- `display` defaults to `inline`, not `flex`
- `border-style` defaults to `none`, so a border needs `BorderStyle = "solid"`. With a style and no width, it is 3px wide
- `transform-origin` and `object-position` default to the center, not the top left
- A negative `scale` mirrors the node instead of hiding it
- `position` defaults to `static`, so the parent of an absolutely positioned node needs `relative`
- Invalid or unsupported CSS values are ignored instead of throwing. `Takumi.Needs` lists them
- An output image can't be larger than 64 megapixels. With an auto `width` or `height`, `devicePixelRatio` counts toward that
- `ScaleX`, `ScaleY`, `TranslateX` and `TranslateY` are gone from `Style`, use `Scale` and `Translate`
- `ImageFormat` only has `Png`, `Jpeg`, `WebP` and `Ico`, the other formats never worked

## License

MIT. `TakumiSharp.Native` embeds the [Geist](https://github.com/vercel/geist-font) font, under the [SIL Open Font License 1.1](takumi-native/assets/Geist-OFL.txt).
