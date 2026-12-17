using System.Collections.Generic;

namespace PddTest.Core.Storage
{
    public enum ThemeMode
    {
        System,
        Light,
        Dark,
        HighContrast,
    }

    /// <summary>User settings. Stored as JSON in the settings table under the key "app".</summary>
    public sealed class AppSettings
    {
        public int ExamQuestionCount { get; set; } = 40;
        public int ExamMinutes { get; set; } = 40;

        /// <summary>Pass threshold in percent. 90 is an assumption: check against the current exam rules.</summary>
        public double PassPercent { get; set; } = 90;

        public bool ShuffleOptions { get; set; } = true;

        /// <summary>Include needs_image questions that have no media of the user in the exam.</summary>
        public bool ExamIncludeWithoutImage { get; set; }

        public int MaxMediaMegabytes { get; set; } = 500;
        public ThemeMode Theme { get; set; } = ThemeMode.System;

        /// <summary>Text scale in percent, 100–150.</summary>
        public int TextScale { get; set; } = 100;

        public bool Animations { get; set; } = true;

        /// <summary>"Әлсіз компьютер" mode. Null means "decide automatically" (on when WPF has no hardware rendering).</summary>
        public bool? LowEndMode { get; set; }

        public bool NavCollapsed { get; set; }

        /// <summary>User-edited "always last" option markers. Null means use config.json and the built-in list.</summary>
        public List<string>? PinnedMarkers { get; set; }

        public AppSettings Clone()
        {
            var c = (AppSettings)MemberwiseClone();
            c.PinnedMarkers = PinnedMarkers == null ? null : new List<string>(PinnedMarkers);
            return c;
        }

        public void Normalize()
        {
            ExamQuestionCount = Clamp(ExamQuestionCount, 5, 200);
            ExamMinutes = Clamp(ExamMinutes, 1, 240);
            if (PassPercent < 1 || PassPercent > 100) PassPercent = 90;
            TextScale = Clamp(TextScale, 100, 150);
            MaxMediaMegabytes = Clamp(MaxMediaMegabytes, 1, 4096);
        }

        private static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
    }
}
