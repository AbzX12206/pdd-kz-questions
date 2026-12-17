using System;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using PddTest.Core.Storage;

namespace PddTest.App.Services
{
    /// <summary>
    /// Swaps the colour dictionary (light, dark, high contrast, or as in Windows), applies the text scale,
    /// animations and the "Әлсіз компьютер" (low-end) mode.
    /// </summary>
    public sealed class ThemeService
    {
        private static readonly (string key, double size)[] BaseSizes =
        {
            ("Font.Small", 13), ("Font.Body", 15), ("Font.Option", 18), ("Font.Question", 22),
            ("Font.Subtitle", 18), ("Font.Title", 26), ("Font.Display", 40),
        };

        private ResourceDictionary? _colors;
        private ThemeMode _mode;

        public ThemeService()
        {
            SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                if (_mode == ThemeMode.System && (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Color || e.Category == UserPreferenceCategory.Accessibility))
                    Application.Current?.Dispatcher.BeginInvoke(new Action(() => ApplyColors(_mode)));
            };
        }

        /// <summary>Theme actually shown (System resolved).</summary>
        public ThemeMode Effective { get; private set; } = ThemeMode.Light;

        public bool AnimationsEnabled { get; private set; } = true;

        /// <summary>No hardware acceleration in WPF (render tier 0).</summary>
        public static bool NoHardwareRendering => (RenderCapability.Tier >> 16) == 0;

        public static bool IsLowEnd(AppSettings s) => s.LowEndMode ?? NoHardwareRendering;

        public void Apply(AppSettings s)
        {
            _mode = s.Theme;
            ApplyColors(s.Theme);

            double scale = Math.Max(1.0, Math.Min(1.5, s.TextScale / 100.0));
            var res = Application.Current.Resources;
            foreach (var (key, size) in BaseSizes)
                res[key] = Math.Round(size * scale, 1);

            bool lowEnd = IsLowEnd(s);
            // Software rendering avoids driver problems on weak or old graphics; it is a process-wide switch.
            RenderOptions.ProcessRenderMode = lowEnd ? RenderMode.SoftwareOnly : RenderMode.Default;
            AnimationsEnabled = s.Animations && !lowEnd && SystemParameters.ClientAreaAnimation;
        }

        private void ApplyColors(ThemeMode mode)
        {
            Effective = Resolve(mode);
            var name = Effective switch
            {
                ThemeMode.Dark => "Dark",
                ThemeMode.HighContrast => "HighContrast",
                _ => "Light",
            };
            var dict = new ResourceDictionary { Source = new Uri("pack://application:,,,/PddTest;component/Themes/Colors." + name + ".xaml", UriKind.Absolute) };
            var merged = Application.Current.Resources.MergedDictionaries;
            if (_colors == null)
                _colors = merged.FirstOrDefault(d => d.Source != null && d.Source.OriginalString.Contains("/Themes/Colors."));
            if (_colors != null)
            {
                int i = merged.IndexOf(_colors);
                merged[i] = dict;
            }
            else
            {
                merged.Insert(0, dict);
            }
            _colors = dict;
        }

        public static ThemeMode Resolve(ThemeMode mode)
        {
            if (mode != ThemeMode.System) return mode;
            if (SystemParameters.HighContrast) return ThemeMode.HighContrast;
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                if (key?.GetValue("AppsUseLightTheme") is int v && v == 0) return ThemeMode.Dark;
            }
            catch (Exception)
            {
                // No access to the registry: light theme.
            }
            return ThemeMode.Light;
        }
    }
}
