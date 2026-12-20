using System;
using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using PddTest.App.Services;

namespace PddTest.App.Converters
{
    public sealed class BoolToVisibilityConverter : IValueConverter
    {
        public bool Invert { get; set; }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool b = value is bool v && v;
            if (Invert) b = !b;
            return b ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => value is Visibility v && (v == Visibility.Visible) != Invert;
    }

    /// <summary>Visible when the value is not null, not an empty string and not an empty collection.</summary>
    public sealed class HasValueToVisibilityConverter : IValueConverter
    {
        public bool Invert { get; set; }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool has = value switch
            {
                null => false,
                string s => s.Length > 0,
                int i => i != 0,
                ICollection c => c.Count > 0,
                _ => true,
            };
            if (Invert) has = !has;
            return has ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>Equality with the converter parameter (enum names as strings); used for RadioButton groups.</summary>
    public sealed class EqualsConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value != null && string.Equals(value.ToString(), parameter?.ToString(), StringComparison.Ordinal);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is bool b) || !b) return Binding.DoNothing;
            if (targetType.IsEnum) return Enum.Parse(targetType, parameter.ToString()!);
            if (targetType == typeof(int) || targetType == typeof(int?)) return int.Parse(parameter.ToString()!, CultureInfo.InvariantCulture);
            return parameter;
        }
    }

    /// <summary>Visible when the value equals the parameter (tabs).</summary>
    public sealed class EqualsToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value != null && string.Equals(value.ToString(), parameter?.ToString(), StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>Line height = font size × 1.4.</summary>
    public sealed class LineHeightConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is double d ? Math.Round(d * 1.4, 1) : 22.0;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>Number × parameter (e.g. font size × 1.5 for the reader's line height, × 38 for an 80-character line).</summary>
    public sealed class MultiplyConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is double d ? Math.Round(d * double.Parse(parameter?.ToString() ?? "1", CultureInfo.InvariantCulture), 1) : 0.0;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>True when the width is at least the parameter (wide layout).</summary>
    public sealed class WidthAtLeastConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is double w && w >= double.Parse(parameter?.ToString() ?? "0", CultureInfo.InvariantCulture);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>File path → decoded thumbnail (cached). Parameter: decode width in pixels.</summary>
    public sealed class ImageConverter : IValueConverter
    {
        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            int width = int.TryParse(parameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var w) ? w : 320;
            return ImageCache.Get(value as string, width);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>Percent 0–100 → width fraction of the parameter (max width).</summary>
    public sealed class PercentToWidthConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            double max = double.Parse(parameter?.ToString() ?? "100", CultureInfo.InvariantCulture);
            double p = value is double d ? d : value is int i ? i : 0;
            return Math.Max(0, Math.Min(max, max * p / 100.0));
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>Resource key → string (for keys chosen at run time).</summary>
    public sealed class StringKeyConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is string key ? Loc.Get(key) : "";

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }

    /// <summary>True when all bound values are equal (a chip that shows the current choice).</summary>
    public sealed class SameValueConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            => values.Length >= 2 && Equals(values[0]?.ToString(), values[1]?.ToString());

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    /// <summary>True for a number above zero.</summary>
    public sealed class PositiveToBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is int i && i > 0;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => Binding.DoNothing;
    }
}
