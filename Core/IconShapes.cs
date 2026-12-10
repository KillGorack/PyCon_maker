using System.Xml.Linq;

namespace IconLibrary.Core;

/// <summary>One drawn part of an icon: path data on the 24x24 canvas, filled and/or stroked.</summary>
public record Shape(string D, bool Fill, bool Stroke);

/// <summary>
/// Reads any icon SVG (Lucide, Inkscape...) into plain shapes on a 24x24 canvas. Transforms and the
/// viewBox are baked into the path data, and all colors and stroke widths are dropped, so every icon
/// takes the customizer's color and stroke width the same way.
/// </summary>
public static class IconShapes
{
    const double Canvas = 24;

    public static List<Shape> Read(string svgText)
    {
        var root = XDocument.Parse(svgText).Root ?? throw new FormatException("empty file");
        if (root.Name.LocalName != "svg") throw new FormatException("not an SVG");
        var shapes = new List<Shape>();
        Walk(root, ViewBoxToCanvas(root), fill: true, stroke: false, shapes);
        if (shapes.Count == 0) throw new FormatException("no shapes");
        return shapes;
    }

    /// <summary>Uniform scale that fits the viewBox into 0..24, centered.</summary>
    static Affine ViewBoxToCanvas(XElement svg)
    {
        var vb = PathData.Numbers((string?)svg.Attribute("viewBox") ?? "");
        double x = 0, y = 0, w, h;
        if (vb.Count == 4) (x, y, w, h) = (vb[0], vb[1], vb[2], vb[3]);
        else (w, h) = (Length(svg, "width", Canvas), Length(svg, "height", Canvas));
        if (w <= 0 || h <= 0) throw new FormatException("no size");
        double s = Canvas / Math.Max(w, h);
        return new Affine(s, 0, 0, s, (Canvas - w * s) / 2 - x * s, (Canvas - h * s) / 2 - y * s);
    }

    static void Walk(XElement el, Affine m, bool fill, bool stroke, List<Shape> shapes)
    {
        if (Prop(el, "display") == "none") return;
        var f = Prop(el, "fill");
        var s = Prop(el, "stroke");
        if (f != null) fill = f != "none";
        if (s != null) stroke = s != "none";
        var t = (string?)el.Attribute("transform");
        if (t != null) m = m.Then(Affine.Parse(t));

        string name = el.Name.LocalName;
        if (name is "svg" or "g" or "a")
        {
            foreach (var child in el.Elements()) Walk(child, m, fill, stroke, shapes);
            return;
        }
        var d = ShapeToD(el, name);
        if (d == null || (!fill && !stroke)) return;
        var segs = PathData.Transform(PathData.Parse(d), m);
        if (segs.Count > 1) shapes.Add(new Shape(PathData.ToD(segs), fill, stroke));
    }

    /// <summary>Path data for a basic shape, or null for anything that isn't drawn (defs, metadata...).</summary>
    static string? ShapeToD(XElement el, string name)
    {
        double N(string a) => Length(el, a, 0);
        string F(double v) => PathData.Fmt(v);
        switch (name)
        {
            case "path":
                return (string?)el.Attribute("d");
            case "line":
                return $"M{F(N("x1"))} {F(N("y1"))} L{F(N("x2"))} {F(N("y2"))}";
            case "polyline":
            case "polygon":
            {
                var p = PathData.Numbers((string?)el.Attribute("points") ?? "");
                if (p.Count < 4) return null;
                var d = "M" + string.Join(" L", Enumerable.Range(0, p.Count / 2).Select(i => $"{F(p[2 * i])} {F(p[2 * i + 1])}"));
                return name == "polygon" ? d + " Z" : d;
            }
            case "circle":
                return Ellipse(N("cx"), N("cy"), N("r"), N("r"));
            case "ellipse":
                return Ellipse(N("cx"), N("cy"), N("rx"), N("ry"));
            case "rect":
            {
                double x = N("x"), y = N("y"), w = N("width"), h = N("height");
                if (w <= 0 || h <= 0) return null;
                bool hasRx = el.Attribute("rx") != null, hasRy = el.Attribute("ry") != null;
                double rx = hasRx ? N("rx") : hasRy ? N("ry") : 0;
                double ry = hasRy ? N("ry") : rx;
                rx = Math.Min(rx, w / 2); ry = Math.Min(ry, h / 2);
                if (rx <= 0 || ry <= 0)
                    return $"M{F(x)} {F(y)} H{F(x + w)} V{F(y + h)} H{F(x)} Z";
                string A(double ex, double ey) => $"A{F(rx)} {F(ry)} 0 0 1 {F(ex)} {F(ey)}";
                return $"M{F(x + rx)} {F(y)} H{F(x + w - rx)} {A(x + w, y + ry)} V{F(y + h - ry)} {A(x + w - rx, y + h)} " +
                       $"H{F(x + rx)} {A(x, y + h - ry)} V{F(y + ry)} {A(x + rx, y)} Z";
            }
            default:
                return null;
        }

        string? Ellipse(double cx, double cy, double rx, double ry) => rx <= 0 || ry <= 0 ? null :
            $"M{F(cx - rx)} {F(cy)} A{F(rx)} {F(ry)} 0 1 0 {F(cx + rx)} {F(cy)} A{F(rx)} {F(ry)} 0 1 0 {F(cx - rx)} {F(cy)} Z";
    }

    /// <summary>A presentation property from the style attribute (wins) or the plain attribute.</summary>
    static string? Prop(XElement el, string key)
    {
        var style = (string?)el.Attribute("style");
        if (style != null)
            foreach (var part in style.Split(';'))
            {
                int i = part.IndexOf(':');
                if (i > 0 && part[..i].Trim() == key) return part[(i + 1)..].Trim();
            }
        return ((string?)el.Attribute(key))?.Trim();
    }

    /// <summary>The number at the start of an attribute ("24mm" reads as 24).</summary>
    static double Length(XElement el, string attr, double fallback)
    {
        var v = PathData.Numbers((string?)el.Attribute(attr) ?? "");
        return v.Count > 0 ? v[0] : fallback;
    }

    // ---------------------------------------------------------------- cache text: one shape per line, "FS|d"

    public static string Serialize(List<Shape> shapes) =>
        string.Join("\n", shapes.Select(s => $"{(s.Fill ? "F" : "")}{(s.Stroke ? "S" : "")}|{s.D}"));

    public static List<Shape> Deserialize(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line =>
        {
            int i = line.IndexOf('|');
            var flags = line[..i];
            return new Shape(line[(i + 1)..], flags.Contains('F'), flags.Contains('S'));
        }).ToList();
}
