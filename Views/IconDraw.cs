using System.Text;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using IconLibrary.Core;

namespace IconLibrary.Views;

/// <summary>The customizer's values: what every preview and export is drawn with.</summary>
public record Style(Color? Color, double StrokeWidth, double Size, bool NonScaling)
{
    public static Style From(Settings s) =>
        new(Avalonia.Media.Color.TryParse(s.Color, out var c) ? c : null, s.StrokeWidth, s.Size, s.NonScaling);
}

/// <summary>Draws icon shapes, and writes them as SVG or PNG.</summary>
public static class IconDraw
{
    sealed record Part(Geometry Geometry, bool Fill, bool Stroke);

    static List<Part> Parts(IconItem item) =>
        (List<Part>)(item.Drawn ??= Build(item.Shapes));

    static List<Part> Build(List<Shape> shapes) =>
        shapes.Select(s => new Part(Geometry.Parse("F1 " + s.D), s.Fill, s.Stroke)).ToList();

    /// <summary>Draws the icon into a square box. The stroke width is in 24x24 icon units, or in pixels when non-scaling.</summary>
    public static void Draw(DrawingContext ctx, IconItem item, Rect box, Color color, Style style) =>
        Draw(ctx, Parts(item), box, color, style.StrokeWidth, style.NonScaling);

    static void Draw(DrawingContext ctx, List<Part> parts, Rect box, Color color, double strokeWidth, bool nonScaling)
    {
        double s = box.Width / 24;
        var brush = new SolidColorBrush(color);
        var pen = new Pen(brush, nonScaling ? strokeWidth / s : strokeWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        using (ctx.PushTransform(Matrix.CreateScale(s, s) * Matrix.CreateTranslation(box.X, box.Y)))
            foreach (var p in parts)
                ctx.DrawGeometry(p.Fill ? brush : null, p.Stroke ? pen : null, p.Geometry);
    }

    /// <summary>Lucide-style SVG: settings on the root, plain shapes inside.</summary>
    public static string Svg(IconItem item, Style style)
    {
        string color = style.Color is { } c ? $"#{c.R:x2}{c.G:x2}{c.B:x2}" : "currentColor";
        string size = PathData.Fmt(style.Size), sw = PathData.Fmt(style.StrokeWidth);
        string extra = style.NonScaling ? " vector-effect=\"non-scaling-stroke\"" : "";
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{size}\" height=\"{size}\" viewBox=\"0 0 24 24\" fill=\"none\" " +
                  $"stroke=\"{color}\" stroke-width=\"{sw}\" stroke-linecap=\"round\" stroke-linejoin=\"round\">\n");
        foreach (var s in item.Shapes)
        {
            string paint = (s.Fill ? $" fill=\"{color}\"" : "") + (s.Stroke ? "" : " stroke=\"none\"");
            sb.Append($"  <path d=\"{s.D}\"{paint}{extra} />\n");
        }
        return sb.Append("</svg>\n").ToString();
    }

    /// <summary>PNG at the customizer size. "Default" color has no meaning in a PNG, so it is black.</summary>
    public static void Png(IconItem item, Style style, string file)
    {
        int px = (int)Math.Round(style.Size);
        using var bmp = new RenderTargetBitmap(new PixelSize(px, px), new Vector(96, 96));
        using (var ctx = bmp.CreateDrawingContext())
            Draw(ctx, item, new Rect(0, 0, px, px), style.Color ?? Colors.Black, style);
        bmp.Save(file);
    }

    /// <summary>A small built-in UI icon (Assets/ui), drawn in the control's foreground.</summary>
    public static IconItem UiIcon(string name)
    {
        using var stream = Avalonia.Platform.AssetLoader.Open(new Uri($"avares://IconLibrary/Assets/ui/{name}.svg"));
        var text = new StreamReader(stream).ReadToEnd();
        return new IconItem(name, "", name, IconShapes.Serialize(IconShapes.Read(text)));
    }
}
