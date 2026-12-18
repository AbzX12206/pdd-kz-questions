using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using PddTest.Core.Stats;

namespace PddTest.App.Controls
{
    /// <summary>
    /// Daily chart drawn with WPF only: bars for the number of answers, a polyline for accuracy (0–100%).
    /// Bars use the accent colour, the line uses the text colour with point markers, so the two differ without colour.
    /// </summary>
    public sealed class DayChart : FrameworkElement
    {
        public static readonly DependencyProperty DaysProperty = DependencyProperty.Register(
            nameof(Days), typeof(IReadOnlyList<DayPoint>), typeof(DayChart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty BarBrushProperty = DependencyProperty.Register(
            nameof(BarBrush), typeof(Brush), typeof(DayChart), new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(
            nameof(LineBrush), typeof(Brush), typeof(DayChart), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty GridBrushProperty = DependencyProperty.Register(
            nameof(GridBrush), typeof(Brush), typeof(DayChart), new FrameworkPropertyMetadata(Brushes.LightGray, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
            typeof(DayChart), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

        public IReadOnlyList<DayPoint>? Days
        {
            get => (IReadOnlyList<DayPoint>?)GetValue(DaysProperty);
            set => SetValue(DaysProperty, value);
        }

        public Brush BarBrush { get => (Brush)GetValue(BarBrushProperty); set => SetValue(BarBrushProperty, value); }
        public Brush LineBrush { get => (Brush)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
        public Brush GridBrush { get => (Brush)GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }
        public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

        protected override void OnRender(DrawingContext dc)
        {
            var days = Days;
            double w = ActualWidth, h = ActualHeight;
            if (days == null || days.Count == 0 || w < 40 || h < 40) return;

            const double left = 36, bottom = 22, top = 8;
            double plotW = w - left - 4, plotH = h - bottom - top;
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var typeface = new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            var gridPen = new Pen(GridBrush, 1);

            // Horizontal grid at 0, 50, 100 %.
            foreach (var p in new[] { 0, 50, 100 })
            {
                double y = top + plotH - plotH * p / 100.0;
                dc.DrawLine(gridPen, new Point(left, y), new Point(left + plotW, y));
                var ft = new FormattedText(p + "%", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, Foreground, dpi);
                dc.DrawText(ft, new Point(0, y - ft.Height / 2));
            }

            int max = Math.Max(1, days.Max(d => d.Answers));
            double slot = plotW / days.Count;
            double barW = Math.Max(2, slot * 0.6);
            var points = new List<Point>();
            for (int i = 0; i < days.Count; i++)
            {
                var d = days[i];
                double x = left + slot * i + (slot - barW) / 2;
                if (d.Answers > 0)
                {
                    double bh = plotH * 0.8 * d.Answers / max;
                    dc.DrawRoundedRectangle(BarBrush, null, new Rect(x, top + plotH - bh, barW, bh), 2, 2);
                    points.Add(new Point(left + slot * i + slot / 2, top + plotH - plotH * d.Accuracy / 100.0));
                }
                if (i == 0 || i == days.Count - 1 || i == days.Count / 2)
                {
                    var label = new FormattedText(d.Day.ToString("dd.MM", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, Foreground, dpi);
                    dc.DrawText(label, new Point(Math.Min(w - label.Width, Math.Max(left, left + slot * i + slot / 2 - label.Width / 2)), h - bottom + 4));
                }
            }

            if (points.Count > 0)
            {
                var linePen = new Pen(LineBrush, 2) { LineJoin = PenLineJoin.Round };
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    ctx.BeginFigure(points[0], false, false);
                    ctx.PolyLineTo(points.Skip(1).ToList(), true, true);
                }
                geo.Freeze();
                dc.DrawGeometry(null, linePen, geo);
                foreach (var p in points) dc.DrawEllipse(LineBrush, null, p, 3, 3);
            }
        }
    }
}
