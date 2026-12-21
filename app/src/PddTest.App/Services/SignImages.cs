using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PddTest.Core.Common;
using PddTest.Core.Signs;

namespace PddTest.App.Services
{
    /// <summary>
    /// Turns the sign SVG files (a small subset, see SvgLite) into frozen vector DrawingImages.
    /// No SVG library and no WebView: shapes become WPF geometries, text is drawn with the embedded Noto Sans.
    /// A picture stays sharp at any scale (200 % included) and costs a few KB of geometry; images are cached.
    /// </summary>
    public sealed class SignImages
    {
        private static readonly FontFamily Font = new FontFamily(new Uri("pack://application:,,,/PddTest;component/"), "./Assets/Fonts/#Noto Sans");
        private readonly string _dataDir;
        private readonly ILog _log;
        private readonly Dictionary<string, ImageSource?> _cache = new Dictionary<string, ImageSource?>(StringComparer.Ordinal);

        public SignImages(string dataDir, ILog log)
        {
            _dataDir = dataDir;
            _log = log;
        }

        /// <summary>
        /// The picture of a record (official raster image or drawn SVG), or null when it has none or the file cannot be read.
        /// </summary>
        public ImageSource? Get(SignRecord? r)
        {
            if (r?.Image == null) return null;
            lock (_cache)
            {
                if (_cache.TryGetValue(r.Image, out var img)) return img;
                img = Load(r.Image, r.ImageFormat);
                _cache[r.Image] = img;
                return img;
            }
        }

        /// <summary>A drawn SVG of the data folder (a scene of a road situation), cached like sign pictures.</summary>
        public ImageSource? GetSvg(string relative)
        {
            lock (_cache)
            {
                if (_cache.TryGetValue(relative, out var img)) return img;
                img = Load(relative, "svg");
                _cache[relative] = img;
                return img;
            }
        }

        private ImageSource? Load(string relative, string? format)
        {
            try
            {
                var path = Path.GetFullPath(Path.Combine(_dataDir, relative.Replace('/', Path.DirectorySeparatorChar)));
                var root = Path.GetFullPath(_dataDir);
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("picture path outside the data folder");
                if (format == "svg") return Build(SvgLite.Parse(File.ReadAllText(path)));
                if (format == "jpeg" || format == "png") return LoadBitmap(path);
                throw new InvalidOperationException("unknown picture format: " + format);
            }
            catch (Exception ex)
            {
                _log.Error("Sign picture could not be read: " + relative, ex);
                return null;
            }
        }

        /// <summary>Official images are small (about 230 px): decoded once, frozen, file not kept open.</summary>
        private static BitmapImage LoadBitmap(string path)
        {
            var bmp = new BitmapImage();
            using (var fs = File.OpenRead(path))
            {
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.StreamSource = fs;
                bmp.EndInit();
            }
            bmp.Freeze();
            return bmp;
        }

        public static DrawingImage Build(SvgDocument doc)
        {
            var group = new DrawingGroup();
            using (var dc = group.Open())
            {
                // Transparent frame so the image keeps the viewBox size even when shapes do not reach the edges.
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(doc.ViewX, doc.ViewY, doc.ViewWidth, doc.ViewHeight));
                foreach (var s in doc.Shapes) Draw(dc, s);
            }
            group.ClipGeometry = new RectangleGeometry(new Rect(doc.ViewX, doc.ViewY, doc.ViewWidth, doc.ViewHeight));
            group.Freeze();
            var img = new DrawingImage(group);
            img.Freeze();
            return img;
        }

        private static void Draw(DrawingContext dc, SvgShape s)
        {
            Geometry? g = s.Kind switch
            {
                SvgShapeKind.Rect => new RectangleGeometry(new Rect(s.X, s.Y, Math.Max(0, s.Width), Math.Max(0, s.Height)), s.Rx, s.Rx),
                SvgShapeKind.Circle => new EllipseGeometry(new Point(s.X, s.Y), s.R, s.R),
                SvgShapeKind.Polygon => Polygon(s),
                SvgShapeKind.Path => Geometry.Parse(s.PathData),
                SvgShapeKind.Text => TextGeometry(s),
                _ => null,
            };
            if (g == null) return;
            if (!s.Transform.IsIdentity)
            {
                var t = s.Transform;
                g = g.Clone();
                g.Transform = new MatrixTransform(new Matrix(t.A, t.B, t.C, t.D, t.E, t.F));
            }
            var fill = s.Fill.HasValue ? Brush(s.Fill.Value) : null;
            Pen? pen = null;
            if (s.Stroke.HasValue && s.StrokeWidth > 0)
            {
                pen = new Pen(Brush(s.Stroke.Value), s.StrokeWidth)
                {
                    LineJoin = s.LineJoin == "round" ? PenLineJoin.Round : s.LineJoin == "bevel" ? PenLineJoin.Bevel : PenLineJoin.Miter,
                    StartLineCap = Cap(s.LineCap),
                    EndLineCap = Cap(s.LineCap),
                };
                pen.Freeze();
            }
            if (s.Kind == SvgShapeKind.Path && fill == null && pen == null) return;
            dc.DrawGeometry(fill, pen, g);
        }

        private static PenLineCap Cap(string c) => c == "round" ? PenLineCap.Round : c == "square" ? PenLineCap.Square : PenLineCap.Flat;

        private static Geometry Polygon(SvgShape s)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(s.Points[0].X, s.Points[0].Y), true, true);
                for (int i = 1; i < s.Points.Count; i++) c.LineTo(new Point(s.Points[i].X, s.Points[i].Y), true, true);
            }
            g.Freeze();
            return g;
        }

        private static Geometry TextGeometry(SvgShape s)
        {
            var tf = new Typeface(Font, FontStyles.Normal, s.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
#pragma warning disable CS0618 // pixelsPerDip does not matter: the text becomes a vector geometry
            var ft = new FormattedText(s.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, s.FontSize, Brushes.Black);
#pragma warning restore CS0618
            double x = s.Anchor == "middle" ? s.X - ft.Width / 2 : s.Anchor == "end" ? s.X - ft.Width : s.X;
            // SVG y is the baseline.
            return ft.BuildGeometry(new Point(x, s.Y - ft.Baseline));
        }

        private static SolidColorBrush Brush(uint argb)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
            b.Freeze();
            return b;
        }
    }
}
