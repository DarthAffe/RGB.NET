[RGB.NET](https://github.com/DarthAffe/RGB.NET) Rendering-Package.

Contains LED groups, brushes, decorators, textures, gradients and blend modes to draw on the LEDs of a surface.

## Getting Started
```csharp
// Create a group containing all LEDs of the surface, including the ones of devices attached later
SurfaceLedGroup allLeds = new(surface);

// Create a rainbow gradient
RainbowGradient rainbow = new();

// Animate the gradient to steadily move
rainbow.AddDecorator(new MoveGradientDecorator());

// Create a texture drawing that gradient and a brush drawing the texture on the group
allLeds.Brush = new TextureBrush(new ConicalGradientTexture(rainbow));
```

A group is drawn on every frame as long as it's attached to a surface. Groups created with a surface are attached right away, otherwise use `Attach` and `Detach`.

## Groups
- `SurfaceLedGroup` contains every LED of the surface.
- `ListLedGroup` contains the LEDs added to it.
- `RectangleLedGroup` contains the LEDs inside a rectangle on the surface.

```csharp
ListLedGroup wasd = new(surface, keyboard.Leds.Where(led => led.Id is LedId.Keyboard_W or LedId.Keyboard_A or LedId.Keyboard_S or LedId.Keyboard_D)) { Brush = new SolidColorBrush(Color.FromRgb(255, 0, 0)) };
RectangleLedGroup left = new(surface, new Rectangle(0, 0, 200, 100)) { Brush = new SolidColorBrush(Color.FromRgb(0, 0, 255)) };
```

Groups are drawn in ascending `ZIndex`. `Opacity` and `BlendMode` control how a group is mixed into the colors below, `IsEnabled` hides it.  
The surface is cleared after every commit, so a LED no group draws on is off. Set `SurfaceOptions.ClearAfterCommit` to `false` to keep the colors between frames.

## Brushes and Textures
- `SolidColorBrush` draws one color.
- `TextureBrush` samples a texture at the position of every LED.

By default a brush is stretched over the LEDs of its group. With `Mode = RenderMode.Absolute` it covers the whole surface, so neighbouring groups continue the same texture.

Available textures are `LinearGradientTexture`, `RadialGradientTexture`, `ConicalGradientTexture`, `NoiseTexture` (with `PerlinNoise` or `ValueNoise`) and `ImageTexture`, which samples an image ([HPPH](https://github.com/DarthAffe/HPPH)).  
`PixelTexture` draws an array of colors. For your own pixel data derive from `PixelTexture<T>`: it only needs the pixels and how to convert one to a color. How the pixels of an area are combined is decided by an `ISampler<T>`, `PixelTexture` averages them with the `AverageColorSampler` by default.  
Gradients are either a `LinearGradient` with your own `GradientStop`s or a `RainbowGradient`.

## Decorators
Decorators are added to brushes or gradients and change them every frame.
- `MoveGradientDecorator` moves a gradient.
- `FlashDecorator` lets a brush flash.

```csharp
SolidColorBrush brush = new(Color.FromRgb(255, 255, 255));
brush.AddDecorator(new FlashDecorator());
```
