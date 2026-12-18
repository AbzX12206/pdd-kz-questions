using PddTest.Core.Common;
using Xunit;

namespace PddTest.Core.Tests
{
    public class WindowFitTests
    {
        // Screen in pixels, Windows scale, taskbar height in pixels at that scale.
        [Theory]
        [InlineData(1024, 768, 1.00, 40)]
        [InlineData(1366, 768, 1.00, 40)]
        [InlineData(1366, 768, 1.25, 50)]
        [InlineData(1366, 768, 1.50, 60)]
        [InlineData(1920, 1080, 1.50, 60)]
        [InlineData(1920, 1080, 2.00, 80)]
        [InlineData(1024, 768, 2.00, 80)]
        public void Default_window_always_fits_the_work_area(int sw, int sh, double scale, int taskbar)
        {
            var work = WindowFit.WorkAreaToDip(0, 0, sw, sh - taskbar, scale);
            // Default window 1280×800, centred; also a window left far off-screen from an earlier session.
            foreach (var start in new[] { new DipRect(double.NaN, double.NaN, 1280, 800), new DipRect(3000, -200, 1280, 800), new DipRect(-500, 900, 960, 600) })
            {
                var r = WindowFit.Fit(work, start);
                Assert.True(work.Contains(r.Window), $"{r.Window} is outside {work}");
                Assert.True(r.MinWidth <= work.Width && r.MinHeight <= work.Height);
                Assert.True(r.Window.Width >= r.MinWidth && r.Window.Height >= r.MinHeight);
            }
        }

        [Fact]
        public void Min_size_is_kept_when_the_screen_is_big_enough()
        {
            var work = WindowFit.WorkAreaToDip(0, 0, 1366, 728, 1.0);
            var r = WindowFit.Fit(work, new DipRect(10, 10, 500, 400));
            Assert.Equal(960, r.MinWidth);
            Assert.Equal(600, r.MinHeight);
            Assert.Equal(960, r.Window.Width);
            Assert.Equal(600, r.Window.Height);
        }

        [Fact]
        public void Min_size_shrinks_to_a_small_work_area()
        {
            // 1366×768 at 150 % with a 60 px taskbar: 910.7×472 DIP.
            var work = WindowFit.WorkAreaToDip(0, 0, 1366, 708, 1.5);
            var r = WindowFit.Fit(work, new DipRect(double.NaN, double.NaN, 1280, 800));
            Assert.Equal(work.Width, r.MinWidth, 3);
            Assert.Equal(work.Height, r.MinHeight, 3);
            Assert.Equal(work.Width, r.Window.Width, 3);
            Assert.Equal(work.Height, r.Window.Height, 3);
        }

        [Fact]
        public void Work_area_on_a_second_monitor_with_taskbar_on_top()
        {
            var work = WindowFit.WorkAreaToDip(1920, 40, 3286, 768, 1.0);
            var r = WindowFit.Fit(work, new DipRect(0, 0, 1280, 800));
            Assert.Equal(1920, r.Window.X);
            Assert.Equal(40, r.Window.Y);
            Assert.True(work.Contains(r.Window));
        }

        [Theory]
        [InlineData(1200, 700, double.NaN, double.NaN)]
        [InlineData(900, 700, 940, double.NaN)]
        [InlineData(1200, 480, double.NaN, 560)]
        [InlineData(700, 400, 940, 560)]
        public void Content_scrolls_only_when_the_viewport_is_smaller_than_the_minimum(double vw, double vh, double ew, double eh)
        {
            var (w, h) = WindowFit.ContentSize(vw, vh, 940, 560);
            Assert.Equal(ew, w);
            Assert.Equal(eh, h);
        }
    }
}
