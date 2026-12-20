using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using PddTest.App.ViewModels;

namespace PddTest.App.Controls
{
    /// <summary>Fills a TextBlock with text segments; search hits get a theme background (Brush.FlagSoft, current hit Brush.AccentSoft).</summary>
    public static class Highlight
    {
        public static readonly DependencyProperty SegmentsProperty = DependencyProperty.RegisterAttached(
            "Segments", typeof(IReadOnlyList<TextSegment>), typeof(Highlight), new PropertyMetadata(null, OnChanged));

        public static IReadOnlyList<TextSegment>? GetSegments(DependencyObject d) => (IReadOnlyList<TextSegment>?)d.GetValue(SegmentsProperty);

        public static void SetSegments(DependencyObject d, IReadOnlyList<TextSegment>? value) => d.SetValue(SegmentsProperty, value);

        private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is TextBlock tb)) return;
            tb.Inlines.Clear();
            if (!(e.NewValue is IReadOnlyList<TextSegment> segs)) return;
            foreach (var s in segs)
            {
                var run = new Run(s.Text);
                if (s.Mark == 1) run.SetResourceReference(TextElement.BackgroundProperty, "Brush.FlagSoft");
                else if (s.Mark == 2)
                {
                    run.SetResourceReference(TextElement.BackgroundProperty, "Brush.AccentSoft");
                    run.FontWeight = FontWeights.Bold;
                    run.TextDecorations = TextDecorations.Underline;
                }
                tb.Inlines.Add(run);
            }
        }
    }
}
