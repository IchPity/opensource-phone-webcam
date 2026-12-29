#:package SkiaSharp@4.159.0

// Creates the icons of both apps and the pictures of the installer from logo.svg and logo-small.svg.
// Run it in this folder after changing one of them: dotnet run generate.cs

using System.Globalization;
using System.Numerics;
using System.Xml.Linq;
using SkiaSharp;

const string Notice = "Created by assets/generate.cs. Change logo.svg instead of this file.";

var logo = Logo.Load("logo.svg");
var small = Logo.Load("logo-small.svg");

int[] traySizes = [16, 20, 24, 28, 32, 40, 48];
WriteIcon("windows/phone-webcam.ico", [16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 128, 256], source => source);
WriteIcon("windows/tray.ico", traySizes, source => source);
WriteIcon("windows/tray-live.ico", traySizes, WithLiveDot);
WriteIcon("windows/tray-off.ico", traySizes, Muted);
WriteXaml("windows/Logo.xaml");
WriteInstallerPicture("windows/installer-dialog.bmp", width: 493, height: 312, tintedWidth: 164, logoSize: 116, x: 24, y: 28);
WriteInstallerPicture("windows/installer-banner.bmp", width: 493, height: 58, tintedWidth: 493, logoSize: 44, x: 439, y: 7);

// An adaptive icon is 108 units wide, but only a circle of 66 in the middle is always visible.
WriteVector("android/res/drawable/ic_launcher_foreground.xml", logo, canvas: 108, content: 56);
WriteVector("android/res/drawable/ic_launcher_monochrome.xml", logo, canvas: 108, content: 56, singleColor: "#000000");
WriteVector("android/res/drawable/ic_logo.xml", logo, canvas: 64, content: 64);
WriteVector("android/res/drawable/ic_notification.xml", small, canvas: 24, content: 21, singleColor: "#ffffff");

// The camera is on: a green dot with a gap around it.
static Logo WithLiveDot(Logo source)
{
    var unit = source.Size / 16;
    var center = new Vector2(12.4f, 12.4f) * unit;
    return source with
    {
        Shapes = [.. source.Shapes, Shape.Circle(center, 4.6f * unit, Shape.Erase), Shape.Circle(center, 3.6f * unit, "#1e9e4a")],
    };
}

// No phone is connected: the same picture in gray.
static Logo Muted(Logo source) => source with
{
    Shapes = [.. source.Shapes.Select(shape => shape with { Color = shape.IsLight ? "#ffffff" : "#7f8f93" })],
};

void WriteIcon(string file, int[] sizes, Func<Logo, Logo> change)
{
    var images = sizes.Select(size =>
    {
        using var picture = Render(change(size <= 20 ? small : logo), size);
        return size <= 64 ? Bitmap(picture) : picture.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }).ToList();
    using var writer = new BinaryWriter(File.Create(file));
    writer.Write([0, 0, 1, 0]);
    writer.Write((short)sizes.Length);
    var offset = 6 + 16 * sizes.Length;
    foreach (var (size, image) in sizes.Zip(images))
    {
        writer.Write([(byte)size, (byte)size, 0, 0, 1, 0, 32, 0]); // 256 is written as 0
        writer.Write(image.Length);
        writer.Write(offset);
        offset += image.Length;
    }

    images.ForEach(writer.Write);
}

static SKBitmap Render(Logo source, int size)
{
    var bitmap = new SKBitmap(size, size, SKColorType.Bgra8888, SKAlphaType.Unpremul);
    using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
    surface.Canvas.Scale(size / source.Size);
    foreach (var shape in source.Shapes)
    {
        using var path = SKPath.ParseSvgPathData(shape.PathData());
        using var paint = new SKPaint { IsAntialias = true };
        if (shape.Color == Shape.Erase)
        {
            paint.BlendMode = SKBlendMode.Clear;
        }
        else
        {
            paint.Color = SKColor.Parse(shape.Color);
        }

        surface.Canvas.DrawPath(path, paint);
    }

    using var image = surface.Snapshot();
    image.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0);
    return bitmap;
}

// Small images are stored uncompressed, because not every program reads PNG inside an icon.
static byte[] Bitmap(SKBitmap bitmap)
{
    var size = bitmap.Width;
    var pixels = bitmap.GetPixelSpan();
    var rowBytes = size * 4;
    var maskBytes = (size + 31) / 32 * 4 * size;
    using var stream = new MemoryStream();
    using var writer = new BinaryWriter(stream);
    WriteBitmapHeader(writer, size, size * 2, bitsPerPixel: 32, rowBytes * size + maskBytes); // picture and mask
    for (var y = size - 1; y >= 0; y--)
    {
        writer.Write(pixels.Slice(y * rowBytes, rowBytes));
    }

    writer.Write(new byte[maskBytes]); // the transparency is in the picture itself
    return stream.ToArray();
}

static void WriteBitmapHeader(BinaryWriter writer, int width, int height, short bitsPerPixel, int bytes)
{
    writer.Write(40);
    writer.Write(width);
    writer.Write(height);
    writer.Write((short)1);
    writer.Write(bitsPerPixel);
    writer.Write(0);
    writer.Write(bytes);
    writer.Write(new byte[16]);
}

// The installer writes its texts over these pictures. The part without the tint has the color of its windows, because
// the background of a checkbox there is not transparent.
void WriteInstallerPicture(string file, int width, int height, int tintedWidth, int logoSize, int x, int y)
{
    using var picture = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
    using (var canvas = new SKCanvas(picture))
    {
        using var tint = new SKPaint { Color = SKColor.Parse("#ddf1f3") };
        using var mark = Render(logo, logoSize);
        canvas.Clear(SKColor.Parse("#f0f0f0"));
        canvas.DrawRect(0, 0, tintedWidth, height, tint);
        canvas.DrawBitmap(mark, x, y, SKSamplingOptions.Default);
    }

    const int HeaderBytes = 54;
    var rowBytes = (width * 3 + 3) / 4 * 4;
    using var writer = new BinaryWriter(File.Create(file));
    writer.Write("BM"u8);
    writer.Write(HeaderBytes + rowBytes * height);
    writer.Write(0);
    writer.Write(HeaderBytes);
    WriteBitmapHeader(writer, width, height, bitsPerPixel: 24, rowBytes * height);
    var row = new byte[rowBytes];
    for (var line = height - 1; line >= 0; line--)
    {
        for (var column = 0; column < width; column++)
        {
            var color = picture.GetPixel(column, line);
            (row[column * 3], row[column * 3 + 1], row[column * 3 + 2]) = (color.Blue, color.Green, color.Red);
        }

        writer.Write(row);
    }
}

void WriteXaml(string file)
{
    var shapes = logo.Shapes.Select(shape =>
        $"""        <GeometryDrawing Brush="{shape.Color}" Geometry="{shape.PathData()}" />""");
    Write(file, $"""
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                            xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <!-- {Notice} -->
          <DrawingImage x:Key="Logo">
            <DrawingImage.Drawing>
              <DrawingGroup>
                <GeometryDrawing Brush="Transparent" Geometry="M0,0L64,0L64,64L0,64Z" />
        {string.Join("\n", shapes)}
              </DrawingGroup>
            </DrawingImage.Drawing>
          </DrawingImage>
        </ResourceDictionary>
        """);
}

// With a single color, the light shapes become holes in the dark ones.
void WriteVector(string file, Logo source, int canvas, float content, string? singleColor = null)
{
    var paths = singleColor is null
        ? source.Shapes.Select(shape => (shape.Color, Data: shape.PathData()))
        : [(singleColor, string.Concat(source.Shapes.Select(shape => shape.PathData(reverse: shape.IsLight))))];
    var scale = Number(content / source.Size);
    var margin = Number((canvas - content) / 2);
    var lines = paths.Select(path =>
        $"""        <path android:fillColor="{path.Item1}" android:pathData="{path.Data}" />""");
    Write(file, $"""
        <?xml version="1.0" encoding="utf-8"?>
        <!-- {Notice} -->
        <vector xmlns:android="http://schemas.android.com/apk/res/android"
            android:width="{canvas}dp"
            android:height="{canvas}dp"
            android:viewportWidth="{canvas}"
            android:viewportHeight="{canvas}">
            <group
                android:scaleX="{scale}"
                android:scaleY="{scale}"
                android:translateX="{margin}"
                android:translateY="{margin}">
        {string.Join("\n", lines)}
            </group>
        </vector>
        """);
}

static void Write(string file, string text) => File.WriteAllText(file, text.ReplaceLineEndings("\n") + "\n");

static string Number(float value) => MathF.Round(value, 3).ToString(CultureInfo.InvariantCulture);

/// <summary>The few SVG elements the logo is made of: circle, polygon, rect with rx, and g with rotate.</summary>
sealed record Logo(float Size, List<Shape> Shapes)
{
    public static Logo Load(string file)
    {
        var svg = XElement.Load(file);
        var shapes = new List<Shape>();
        Read(svg, Matrix3x2.Identity);
        return new Logo(Numbers(svg, "viewBox")[2], shapes);

        void Read(XElement parent, Matrix3x2 matrix)
        {
            foreach (var element in parent.Elements())
            {
                switch (element.Name.LocalName)
                {
                    case "title":
                        break;
                    case "g":
                        var rotation = Numbers(element, "transform");
                        var center = new Vector2(rotation[1], rotation[2]);
                        Read(element, Matrix3x2.CreateRotation(rotation[0] * MathF.PI / 180, center) * matrix);
                        break;
                    case "circle":
                        shapes.Add(Shape.Circle(Vector2.Transform(new(Number("cx"), Number("cy")), matrix), Number("r"), Fill()));
                        break;
                    case "rect":
                        var (left, top, radius) = (Number("x"), Number("y"), Number("rx"));
                        var (right, bottom) = (left + Number("width"), top + Number("height"));
                        Add([new(left, top + radius), new(left + radius, top), new(right - radius, top), new(right, top + radius),
                            new(right, bottom - radius), new(right - radius, bottom), new(left + radius, bottom), new(left, bottom - radius)], radius);
                        break;
                    case "polygon":
                        Add(Numbers(element, "points").Chunk(2).Select(p => new Vector2(p[0], p[1])), 0);
                        break;
                    default:
                        throw new NotSupportedException($"{file}: <{element.Name.LocalName}>");
                }

                float Number(string name) => Numbers(element, name)[0];

                string Fill() => element.Attribute("fill")!.Value;

                void Add(IEnumerable<Vector2> points, float r) =>
                    shapes.Add(new Shape([.. points.Select(p => Vector2.Transform(p, matrix))], r, Fill()));
            }
        }
    }

    static float[] Numbers(XElement element, string name) =>
        [.. element.Attribute(name)!.Value.Split([' ', ',', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Where(part => part != "rotate")
            .Select(part => float.Parse(part, CultureInfo.InvariantCulture))];
}

/// <summary>A closed outline. With a radius, every second side is an arc, and with two points both sides are.</summary>
sealed record Shape(Vector2[] Points, float Radius, string Color)
{
    public const string Erase = "none";

    public bool IsLight => SKColor.Parse(Color).Green > 200;

    public static Shape Circle(Vector2 center, float radius, string color) =>
        new([center - new Vector2(radius, 0), center + new Vector2(radius, 0)], radius, color);

    public string PathData(bool reverse = false)
    {
        var points = reverse ? [.. Points.Reverse()] : Points;
        var data = $"M{Format(points[0])}";
        for (var i = 1; i <= points.Length; i++)
        {
            var isArc = Radius > 0 && (Points.Length == 2 || i % 2 == 1);
            var start = Format(points[i - 1]);
            var end = Format(points[i % points.Length]);
            if (isArc)
            {
                data += $"A{Format(new(Radius))} 0 0,{(reverse ? 0 : 1)} {end}";
            }
            else if (start != end && i < points.Length)
            {
                data += $"L{end}";
            }
        }

        return data + "Z";
    }

    static string Format(Vector2 p) => string.Create(CultureInfo.InvariantCulture, $"{MathF.Round(p.X, 3)},{MathF.Round(p.Y, 3)}");
}
