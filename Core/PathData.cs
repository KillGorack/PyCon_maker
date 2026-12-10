using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace IconLibrary.Core;

/// <summary>SVG-style affine matrix: x' = A*x + C*y + E, y' = B*x + D*y + F.</summary>
public readonly record struct Affine(double A, double B, double C, double D, double E, double F)
{
    public static readonly Affine Identity = new(1, 0, 0, 1, 0, 0);

    /// <summary>The transform that applies <paramref name="n"/> first, then this one.</summary>
    public Affine Then(Affine n) => new(
        A * n.A + C * n.B, B * n.A + D * n.B,
        A * n.C + C * n.D, B * n.C + D * n.D,
        A * n.E + C * n.F + E, B * n.E + D * n.F + F);

    public (double, double) Apply(double x, double y) => (A * x + C * y + E, B * x + D * y + F);

    static readonly Regex Part = new(@"\s*([A-Za-z]+)\s*\(([^)]*)\)\s*,?", RegexOptions.Compiled);

    /// <summary>matrix, translate, scale, rotate, skewX, skewY. Throws FormatException.</summary>
    public static Affine Parse(string? text)
    {
        var m = Identity;
        text = (text ?? "").Trim();
        int pos = 0;
        while (pos < text.Length)
        {
            var mt = Part.Match(text, pos);
            if (!mt.Success || mt.Index != pos) throw new FormatException($"cannot read transform '{text}'");
            var a = PathData.Numbers(mt.Groups[2].Value);
            Affine n = (mt.Groups[1].Value, a.Count) switch
            {
                ("matrix", 6) => new(a[0], a[1], a[2], a[3], a[4], a[5]),
                ("translate", 1) => new(1, 0, 0, 1, a[0], 0),
                ("translate", 2) => new(1, 0, 0, 1, a[0], a[1]),
                ("scale", 1) => new(a[0], 0, 0, a[0], 0, 0),
                ("scale", 2) => new(a[0], 0, 0, a[1], 0, 0),
                ("rotate", 1) => Rotate(a[0]),
                ("rotate", 3) => new Affine(1, 0, 0, 1, a[1], a[2]).Then(Rotate(a[0])).Then(new(1, 0, 0, 1, -a[1], -a[2])),
                ("skewX", 1) => new(1, 0, Math.Tan(a[0] * Math.PI / 180), 1, 0, 0),
                ("skewY", 1) => new(1, Math.Tan(a[0] * Math.PI / 180), 0, 1, 0, 0),
                _ => throw new FormatException($"cannot read transform '{mt.Value.Trim()}'"),
            };
            m = m.Then(n);
            pos = mt.Index + mt.Length;
        }
        return m;
    }

    static Affine Rotate(double deg)
    {
        double r = deg * Math.PI / 180, c = Math.Cos(r), s = Math.Sin(r);
        return new(c, s, -s, c, 0, 0);
    }
}

/// <summary>
/// Path data reduced to absolute M / L / C / Q / Z segments (arcs become cubics, which any affine
/// transform maps exactly), so a transform can be baked into the points.
/// </summary>
public static class PathData
{
    public record Segment(char Cmd, double[] Pts);

    static readonly Regex Num = new(@"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?", RegexOptions.Compiled);

    public static List<double> Numbers(string s) =>
        Num.Matches(s).Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();

    public static List<Segment> Parse(string d)
    {
        var sc = new Scanner(d);
        var segs = new List<Segment>();
        double cx = 0, cy = 0, sx = 0, sy = 0;
        double[]? lastC = null, lastQ = null;
        char? cmd = null;
        while (true)
        {
            char? c = sc.Command();
            if (c is null)
            {
                if (cmd is null || !sc.MoreNumbers()) break;
                c = cmd is 'M' ? 'L' : cmd is 'm' ? 'l' : cmd;
            }
            cmd = c;
            char lo = char.ToLowerInvariant(c.Value);
            bool rel = char.IsLower(c.Value);
            if ("mlhvcsqtaz".IndexOf(lo) < 0) throw new FormatException($"unsupported path command '{c}'");
            if (lo == 'z')
            {
                segs.Add(new('Z', []));
                cx = sx; cy = sy; lastC = lastQ = null;
                continue;
            }
            bool first = true;
            while (first || sc.MoreNumbers())
            {
                first = false;
                double ox = rel ? cx : 0, oy = rel ? cy : 0;
                switch (lo)
                {
                    case 'm':
                        cx = sx = sc.Number() + ox; cy = sy = sc.Number() + oy;
                        segs.Add(new('M', [cx, cy]));
                        lo = 'l'; cmd = rel ? 'l' : 'L';         // further pairs are implicit linetos
                        lastC = lastQ = null;
                        break;
                    case 'l':
                        cx = sc.Number() + ox; cy = sc.Number() + oy;
                        segs.Add(new('L', [cx, cy])); lastC = lastQ = null;
                        break;
                    case 'h':
                        cx = sc.Number() + ox;
                        segs.Add(new('L', [cx, cy])); lastC = lastQ = null;
                        break;
                    case 'v':
                        cy = sc.Number() + oy;
                        segs.Add(new('L', [cx, cy])); lastC = lastQ = null;
                        break;
                    case 'c':
                    case 's':
                    {
                        double x1, y1;
                        if (lo == 'c') { x1 = sc.Number() + ox; y1 = sc.Number() + oy; }
                        else if (lastC != null) { x1 = 2 * cx - lastC[0]; y1 = 2 * cy - lastC[1]; }
                        else { x1 = cx; y1 = cy; }
                        double x2 = sc.Number() + ox, y2 = sc.Number() + oy;
                        double x3 = sc.Number() + ox, y3 = sc.Number() + oy;
                        segs.Add(new('C', [x1, y1, x2, y2, x3, y3]));
                        cx = x3; cy = y3; lastC = [x2, y2]; lastQ = null;
                        break;
                    }
                    case 'q':
                    case 't':
                    {
                        double qx, qy;
                        if (lo == 'q') { qx = sc.Number() + ox; qy = sc.Number() + oy; }
                        else if (lastQ != null) { qx = 2 * cx - lastQ[0]; qy = 2 * cy - lastQ[1]; }
                        else { qx = cx; qy = cy; }
                        double x3 = sc.Number() + ox, y3 = sc.Number() + oy;
                        segs.Add(new('Q', [qx, qy, x3, y3]));
                        cx = x3; cy = y3; lastQ = [qx, qy]; lastC = null;
                        break;
                    }
                    case 'a':
                    {
                        double rx = sc.Number(), ry = sc.Number(), rot = sc.Number();
                        bool large = sc.Flag(), sweep = sc.Flag();
                        double x3 = sc.Number() + ox, y3 = sc.Number() + oy;
                        if (rx == 0 || ry == 0) segs.Add(new('L', [x3, y3]));
                        else segs.AddRange(ArcToCubics(cx, cy, rx, ry, rot, large, sweep, x3, y3).Select(p => new Segment('C', p)));
                        cx = x3; cy = y3; lastC = lastQ = null;
                        break;
                    }
                }
            }
        }
        return segs;
    }

    public static List<Segment> Transform(List<Segment> segs, Affine m)
    {
        if (m == Affine.Identity) return segs;
        return segs.Select(s =>
        {
            var p = new double[s.Pts.Length];
            for (int i = 0; i < p.Length; i += 2) (p[i], p[i + 1]) = m.Apply(s.Pts[i], s.Pts[i + 1]);
            return new Segment(s.Cmd, p);
        }).ToList();
    }

    public static string ToD(List<Segment> segs)
    {
        var sb = new StringBuilder();
        foreach (var s in segs)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(s.Cmd);
            sb.Append(string.Join(" ", s.Pts.Select(Fmt)));
        }
        return sb.ToString();
    }

    public static string Fmt(double v)
    {
        var s = v.ToString("0.####", CultureInfo.InvariantCulture);
        return s == "-0" ? "0" : s;
    }

    /// <summary>SVG endpoint arc to cubic curves, one per quarter turn at most.</summary>
    static List<double[]> ArcToCubics(double x1, double y1, double rx, double ry, double phiDeg, bool large, bool sweep, double x2, double y2)
    {
        var outp = new List<double[]>();
        if (x1 == x2 && y1 == y2) return outp;
        rx = Math.Abs(rx); ry = Math.Abs(ry);
        double phi = phiDeg * Math.PI / 180, cp = Math.Cos(phi), sp = Math.Sin(phi);
        double dx = (x1 - x2) / 2, dy = (y1 - y2) / 2;
        double x1p = cp * dx + sp * dy, y1p = -sp * dx + cp * dy;
        double lam = x1p * x1p / (rx * rx) + y1p * y1p / (ry * ry);
        if (lam > 1) { rx *= Math.Sqrt(lam); ry *= Math.Sqrt(lam); }
        double num = rx * rx * ry * ry - rx * rx * y1p * y1p - ry * ry * x1p * x1p;
        double den = rx * rx * y1p * y1p + ry * ry * x1p * x1p;
        double co = Math.Sqrt(Math.Max(0, num / den)) * (large == sweep ? -1 : 1);
        double cxp = co * rx * y1p / ry, cyp = -co * ry * x1p / rx;
        double cx = cp * cxp - sp * cyp + (x1 + x2) / 2, cy = sp * cxp + cp * cyp + (y1 + y2) / 2;

        static double Ang(double ux, double uy, double vx, double vy) => Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
        double ux = (x1p - cxp) / rx, uy = (y1p - cyp) / ry, vx = (-x1p - cxp) / rx, vy = (-y1p - cyp) / ry;
        double th1 = Ang(1, 0, ux, uy), dth = Ang(ux, uy, vx, vy);
        if (!sweep && dth > 0) dth -= 2 * Math.PI;
        else if (sweep && dth < 0) dth += 2 * Math.PI;
        int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(dth) / (Math.PI / 2) - 1e-9));
        double step = dth / n, alpha = 4.0 / 3 * Math.Tan(step / 4);

        (double, double) Pt(double t) => (cx + rx * Math.Cos(t) * cp - ry * Math.Sin(t) * sp, cy + rx * Math.Cos(t) * sp + ry * Math.Sin(t) * cp);
        (double, double) Dv(double t) => (-rx * Math.Sin(t) * cp - ry * Math.Cos(t) * sp, -rx * Math.Sin(t) * sp + ry * Math.Cos(t) * cp);
        for (int i = 0; i < n; i++)
        {
            double t1 = th1 + i * step, t2 = th1 + (i + 1) * step;
            var (ax, ay) = Pt(t1); var (bx, by) = Pt(t2); var (dax, day) = Dv(t1); var (dbx, dby) = Dv(t2);
            outp.Add([ax + alpha * dax, ay + alpha * day, bx - alpha * dbx, by - alpha * dby, bx, by]);
        }
        var last = outp[^1];
        last[4] = x2; last[5] = y2;                         // land exactly on the requested end point
        return outp;
    }

    sealed class Scanner(string s)
    {
        int _i;

        void SkipSep()
        {
            while (_i < s.Length && (char.IsWhiteSpace(s[_i]) || s[_i] == ',')) _i++;
        }

        public char? Command()
        {
            SkipSep();
            if (_i < s.Length && char.IsLetter(s[_i]) && s[_i] != 'e' && s[_i] != 'E') return s[_i++];
            return null;
        }

        public bool MoreNumbers()
        {
            SkipSep();
            return _i < s.Length && (char.IsDigit(s[_i]) || s[_i] is '-' or '+' or '.');
        }

        public double Number()
        {
            SkipSep();
            var m = Num.Match(s, _i);
            if (!m.Success || m.Index != _i) throw new FormatException($"expected a number at {_i} in path data");
            _i += m.Length;
            return double.Parse(m.Value, CultureInfo.InvariantCulture);
        }

        public bool Flag()
        {
            SkipSep();
            if (_i < s.Length && s[_i] is '0' or '1') return s[_i++] == '1';
            throw new FormatException($"expected an arc flag at {_i} in path data");
        }
    }
}
