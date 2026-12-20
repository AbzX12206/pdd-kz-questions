using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PddTest.Core.Signs
{
    public enum SvgShapeKind
    {
        Rect,
        Circle,
        Polygon,
        Path,
        Text,
    }

    /// <summary>2D affine matrix (a b c d e f), as in SVG: x' = a*x + c*y + e, y' = b*x + d*y + f.</summary>
    public readonly struct Affine
    {
        public Affine(double a, double b, double c, double d, double e, double f)
        {
            A = a; B = b; C = c; D = d; E = e; F = f;
        }

        public double A { get; }
        public double B { get; }
        public double C { get; }
        public double D { get; }
        public double E { get; }
        public double F { get; }

        public static Affine Identity => new Affine(1, 0, 0, 1, 0, 0);

        public bool IsIdentity => A == 1 && B == 0 && C == 0 && D == 1 && E == 0 && F == 0;

        /// <summary>this × other: other is applied first, then this.</summary>
        public Affine Then(Affine outer) => new Affine(
            outer.A * A + outer.C * B, outer.B * A + outer.D * B,
            outer.A * C + outer.C * D, outer.B * C + outer.D * D,
            outer.A * E + outer.C * F + outer.E, outer.B * E + outer.D * F + outer.F);

        public static Affine Translate(double x, double y) => new Affine(1, 0, 0, 1, x, y);

        public static Affine Scale(double sx, double sy) => new Affine(sx, 0, 0, sy, 0, 0);

        public static Affine Rotate(double deg, double cx = 0, double cy = 0)
        {
            double r = deg * Math.PI / 180, cos = Math.Cos(r), sin = Math.Sin(r);
            return Translate(-cx, -cy).Then(new Affine(cos, sin, -sin, cos, 0, 0)).Then(Translate(cx, cy));
        }

        public (double X, double Y) Apply(double x, double y) => (A * x + C * y + E, B * x + D * y + F);
    }

    /// <summary>One drawable element of a sign picture, with styles already inherited.</summary>
    public sealed class SvgShape
    {
        public SvgShapeKind Kind { get; set; }

        /// <summary>ARGB colour, or null for none.</summary>
        public uint? Fill { get; set; }

        public uint? Stroke { get; set; }
        public double StrokeWidth { get; set; } = 1;
        public string LineCap { get; set; } = "butt";
        public string LineJoin { get; set; } = "miter";
        public Affine Transform { get; set; } = Affine.Identity;

        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double Rx { get; set; }
        public double R { get; set; }
        public IReadOnlyList<(double X, double Y)> Points { get; set; } = Array.Empty<(double, double)>();

        /// <summary>Path data (only M L H V Q C Z, absolute or relative; the WPF path syntax reads the same).</summary>
        public string PathData { get; set; } = "";

        public string Text { get; set; } = "";
        public double FontSize { get; set; } = 16;
        public bool Bold { get; set; }

        /// <summary>start | middle | end</summary>
        public string Anchor { get; set; } = "start";
    }

    public sealed class SvgDocument
    {
        public double ViewX { get; set; }
        public double ViewY { get; set; }
        public double ViewWidth { get; set; }
        public double ViewHeight { get; set; }
        public IReadOnlyList<SvgShape> Shapes { get; set; } = Array.Empty<SvgShape>();
    }

    /// <summary>
    /// Reader for the small SVG subset written by scripts/draw_signs.py and checked by scripts/validate_signs.py:
    /// svg, g, rect, circle, polygon, path, text; #RRGGBB colours; rotate/translate/scale transforms.
    /// Anything else (scripts, links, images, styles, entities) is rejected.
    /// </summary>
    public static class SvgLite
    {
        private static readonly XNamespace Ns = "http://www.w3.org/2000/svg";
        private static readonly Regex PathRe = new Regex("^[MLHVQCZmlhvqcz0-9\\s.,\\-]+$", RegexOptions.CultureInvariant);
        private static readonly Regex TransformRe = new Regex("(rotate|translate|scale)\\(([^)]*)\\)", RegexOptions.CultureInvariant);

        public static SvgDocument Parse(string xml)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            XDocument doc;
            using (var sr = new System.IO.StringReader(xml))
            using (var xr = XmlReader.Create(sr, settings))
                doc = XDocument.Load(xr);
            var root = doc.Root ?? throw new FormatException("empty document");
            if (root.Name != Ns + "svg") throw new FormatException("root is not <svg>");
            var vb = Nums(Attr(root, "viewBox") ?? throw new FormatException("no viewBox"));
            if (vb.Count != 4 || vb[2] <= 0 || vb[3] <= 0) throw new FormatException("bad viewBox");
            var shapes = new List<SvgShape>();
            var style = new Style { Fill = 0xFF000000 };
            foreach (var child in root.Elements()) Read(child, style, shapes);
            return new SvgDocument { ViewX = vb[0], ViewY = vb[1], ViewWidth = vb[2], ViewHeight = vb[3], Shapes = shapes };
        }

        private sealed class Style
        {
            public uint? Fill;
            public uint? Stroke;
            public double StrokeWidth = 1;
            public Affine Transform = Affine.Identity;

            public Style Clone() => (Style)MemberwiseClone();
        }

        private static void Read(XElement e, Style parent, List<SvgShape> shapes)
        {
            if (e.Name.Namespace != Ns) throw new FormatException("foreign element " + e.Name);
            foreach (var a in e.Attributes())
            {
                var n = a.Name.LocalName;
                if (a.Name.Namespace != XNamespace.None || n.StartsWith("on", StringComparison.OrdinalIgnoreCase) || n.Contains("href") || n == "style")
                    throw new FormatException("unsupported attribute " + a.Name);
            }
            var s = parent.Clone();
            if (Attr(e, "fill") is string f) s.Fill = Color(f);
            if (Attr(e, "stroke") is string st) s.Stroke = Color(st);
            if (Attr(e, "stroke-width") is string sw) s.StrokeWidth = Num(sw);
            if (Attr(e, "transform") is string tr) s.Transform = Transform(tr).Then(parent.Transform);

            var tag = e.Name.LocalName;
            if (tag == "g")
            {
                foreach (var c in e.Elements()) Read(c, s, shapes);
                return;
            }
            var shape = new SvgShape
            {
                Fill = s.Fill,
                Stroke = s.Stroke,
                StrokeWidth = s.StrokeWidth,
                Transform = s.Transform,
                LineCap = Attr(e, "stroke-linecap") ?? "butt",
                LineJoin = Attr(e, "stroke-linejoin") ?? "miter",
            };
            switch (tag)
            {
                case "rect":
                    shape.Kind = SvgShapeKind.Rect;
                    shape.X = Num(Attr(e, "x") ?? "0");
                    shape.Y = Num(Attr(e, "y") ?? "0");
                    shape.Width = Num(Attr(e, "width") ?? "0");
                    shape.Height = Num(Attr(e, "height") ?? "0");
                    shape.Rx = Num(Attr(e, "rx") ?? "0");
                    break;
                case "circle":
                    shape.Kind = SvgShapeKind.Circle;
                    shape.X = Num(Attr(e, "cx") ?? "0");
                    shape.Y = Num(Attr(e, "cy") ?? "0");
                    shape.R = Num(Attr(e, "r") ?? "0");
                    break;
                case "polygon":
                    shape.Kind = SvgShapeKind.Polygon;
                    var p = Nums(Attr(e, "points") ?? "");
                    if (p.Count < 6 || p.Count % 2 != 0) throw new FormatException("bad polygon");
                    shape.Points = Enumerable.Range(0, p.Count / 2).Select(i => (p[2 * i], p[2 * i + 1])).ToList();
                    break;
                case "path":
                    shape.Kind = SvgShapeKind.Path;
                    var d = (Attr(e, "d") ?? "").Trim();
                    if (d.Length == 0 || !PathRe.IsMatch(d)) throw new FormatException("unsupported path data");
                    shape.PathData = d;
                    break;
                case "text":
                    shape.Kind = SvgShapeKind.Text;
                    shape.X = Num(Attr(e, "x") ?? "0");
                    shape.Y = Num(Attr(e, "y") ?? "0");
                    shape.FontSize = Num(Attr(e, "font-size") ?? "16");
                    var w = Attr(e, "font-weight") ?? "";
                    shape.Bold = w == "bold" || (int.TryParse(w, out var wi) && wi >= 600);
                    shape.Anchor = Attr(e, "text-anchor") ?? "start";
                    if (e.HasElements) throw new FormatException("nested text");
                    shape.Text = e.Value.Trim();
                    break;
                default:
                    throw new FormatException("unsupported element <" + tag + ">");
            }
            shapes.Add(shape);
        }

        private static string? Attr(XElement e, string name) => e.Attribute(name)?.Value;

        public static uint? Color(string v)
        {
            v = v.Trim();
            if (v == "none") return null;
            if (v.Length == 7 && v[0] == '#' && uint.TryParse(v.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
                return 0xFF000000 | rgb;
            throw new FormatException("colour must be #RRGGBB or none: " + v);
        }

        public static Affine Transform(string v)
        {
            var m = Affine.Identity;
            var rest = TransformRe.Replace(v, "").Trim();
            if (rest.Length > 0) throw new FormatException("unsupported transform " + v);
            foreach (Match t in TransformRe.Matches(v))
            {
                var a = Nums(t.Groups[2].Value);
                Affine step = t.Groups[1].Value switch
                {
                    "rotate" when a.Count == 1 => Affine.Rotate(a[0]),
                    "rotate" when a.Count == 3 => Affine.Rotate(a[0], a[1], a[2]),
                    "translate" when a.Count == 1 => Affine.Translate(a[0], 0),
                    "translate" when a.Count == 2 => Affine.Translate(a[0], a[1]),
                    "scale" when a.Count == 1 => Affine.Scale(a[0], a[0]),
                    "scale" when a.Count == 2 => Affine.Scale(a[0], a[1]),
                    _ => throw new FormatException("bad transform " + t.Value),
                };
                // In "A B", B is applied to the shape first, then A.
                m = step.Then(m);
            }
            return m;
        }

        private static double Num(string s) => double.Parse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture);

        private static List<double> Nums(string s)
            => s.Split(new[] { ' ', ',', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).Select(Num).ToList();
    }
}
