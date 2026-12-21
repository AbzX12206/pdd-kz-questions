using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;
using Xunit;
using Xunit.Abstractions;

namespace PddTest.UiTests
{
    /// <summary>
    /// Through the real window (UI Automation): start, exam with 5 questions, a mistake, review of mistakes,
    /// adding a picture, restart, then the saved state (a question due in «Қателер», the picture in the media library).
    /// Controls are found by AutomationId, so the test does not depend on the Kazakh texts.
    /// </summary>
    public sealed class EndToEndTests : IDisposable
    {
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);
        private readonly ITestOutputHelper _out;
        private readonly string _dataDir = Path.Combine(Path.GetTempPath(), "pdd-ui-" + Guid.NewGuid().ToString("N"));
        private readonly UIA3Automation _automation = new UIA3Automation();
        private Application? _app;
        private Window? _window;

        public EndToEndTests(ITestOutputHelper output)
        {
            _out = output;
            // While the app loads the question base its window answers UI Automation slowly; the default 2 s is too short.
            _automation.ConnectionTimeout = TimeSpan.FromSeconds(20);
            _automation.TransactionTimeout = TimeSpan.FromSeconds(20);
        }

        private static string Exe
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("PDDTEST_EXE");
                if (!string.IsNullOrEmpty(env)) return Path.GetFullPath(env);
                // tests/PddTest.UiTests/bin/<cfg>/net48 -> app/src/PddTest.App/bin/Release/net48/win-x64
                return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, @"..\..\..\..\..\src\PddTest.App\bin\Release\net48\win-x64\PddTest.exe"));
            }
        }

        [Fact]
        public void Exam_mistake_review_picture_and_restart_keep_state()
        {
            Assert.True(File.Exists(Exe), "PddTest.exe not found: " + Exe);
            string picture = DrawPicture();

            // 1. Start with an exam of 5 questions.
            Launch("--exam-size", "5");
            Click("Nav.Exam");
            Invoke("Exam.Start");

            // 2. Always the first option: with 3-6 options a mistake is all but certain (all 5 right: < 0.5 %).
            for (int i = 0; i < 10; i++)
            {
                var options = WaitAll("Quiz.Option");
                options[0].AsButton().Invoke();
                var next = Find("Quiz.Next", TimeSpan.FromSeconds(2));
                if (next == null || !next.IsEnabled) break;
                next.AsButton().Invoke();
            }
            Invoke("Quiz.FinishExam");
            Invoke("Dialog.Ok"); // "Finish the exam?"

            // 3. Result: review the mistakes, then back home.
            var review = Find("Result.ReviewMistakes", Wait);
            Assert.True(review != null && review.IsEnabled, "No mistakes after the exam (all 5 answers right by chance?)");
            review!.AsButton().Invoke();
            Assert.NotNull(Find("Quiz.Option", Wait));
            Invoke("Quiz.Close");
            Invoke("Result.Home");

            // 4. A picture through the media library (the standard Windows "Open" dialog).
            Click("Nav.Media");
            Invoke("Media.AddFiles");
            ChooseFileInOpenDialog(picture);
            Assert.True(MediaCount(Wait) >= 1, "The picture did not appear in the media library");

            // 5. Restart: progress and media are kept.
            Close();
            Launch();
            Click("Nav.Errors");
            Assert.NotNull(Find("Errors.Start", Wait)); // the wrong answers are due for repetition
            Click("Nav.Media");
            Assert.True(MediaCount(Wait) >= 1, "The picture is gone after the restart");
            Close();
        }

        // ---------- helpers ----------

        private void Launch(params string[] extra)
        {
            var args = new[] { "--data-dir", "\"" + _dataDir + "\"" }.Concat(extra);
            _app = Application.Launch(new ProcessStartInfo(Exe, string.Join(" ", args)) { UseShellExecute = false });
            // A UIA timeout while the window is still starting is not a failure: ask again for up to a minute.
            var until = DateTime.UtcNow.AddSeconds(60);
            while (true)
            {
                try
                {
                    _window = _app.GetMainWindow(_automation, Wait);
                    if (_window != null) break;
                }
                catch (Exception ex) when (ex is TimeoutException || ex is System.Runtime.InteropServices.COMException)
                {
                    _out.WriteLine("Main window not ready yet: " + ex.Message);
                }
                Assert.True(DateTime.UtcNow < until, "The main window did not answer UI Automation within 60 s");
                System.Threading.Thread.Sleep(1000);
            }
            Assert.NotNull(Find("Nav.Home", Wait)); // the question base is loaded
            _out.WriteLine("Started: " + _window!.Title);
        }

        private void Close()
        {
            if (_app == null) return;
            _app.Close();
            bool exited = Retry.WhileFalse(() => _app.HasExited, TimeSpan.FromSeconds(15), throwOnTimeout: false).Result;
            if (!exited)
            {
                _app.Kill();
                Assert.Fail("The app did not close within 15 s");
            }
            _app.Dispose();
            _app = null;
            _window = null;
        }

        /// <summary>In the main window or in any other window of the app (dialogs are separate windows).</summary>
        private AutomationElement? Find(string id, TimeSpan timeout)
            => Retry.WhileNull(() => FindNow(id), timeout, TimeSpan.FromMilliseconds(200), throwOnTimeout: false).Result;

        private AutomationElement? FindNow(string id)
        {
            var e = _window!.FindFirstDescendant(cf => cf.ByAutomationId(id));
            if (e != null) return e;
            foreach (var w in _app!.GetAllTopLevelWindows(_automation))
            {
                e = w.FindFirstDescendant(cf => cf.ByAutomationId(id));
                if (e != null) return e;
            }
            return null;
        }

        private AutomationElement[] WaitAll(string id)
        {
            var r = Retry.WhileEmpty(() => _window!.FindAllDescendants(cf => cf.ByAutomationId(id)), Wait, TimeSpan.FromMilliseconds(200), throwOnTimeout: false).Result;
            Assert.True(r != null && r.Length > 0, "Not found: " + id);
            return r!;
        }

        private AutomationElement Need(string id)
        {
            var e = Find(id, Wait);
            Assert.True(e != null, "Not found: " + id);
            return e!;
        }

        private void Invoke(string id)
        {
            var e = Need(id);
            Retry.WhileFalse(() => e.IsEnabled, TimeSpan.FromSeconds(10), throwOnTimeout: false);
            e.AsButton().Invoke();
            _out.WriteLine("Invoked " + id);
        }

        /// <summary>Navigation items are radio buttons: their command runs on a real click.</summary>
        private void Click(string id)
        {
            var e = Need(id);
            // The navigation list scrolls on small screens: keyboard focus brings the item into view first.
            e.Focus();
            Wait1();
            e.Click(moveMouse: true);
            Wait1();
            _out.WriteLine("Clicked " + id);
        }

        private static void Wait1() => System.Threading.Thread.Sleep(500);

        private int MediaCount(TimeSpan timeout)
        {
            var list = Find("Media.Items", timeout);
            if (list == null) return 0;
            return Retry.While(() => list.FindAllChildren().Length, n => n == 0, timeout, TimeSpan.FromMilliseconds(200), throwOnTimeout: false).Result;
        }

        private void ChooseFileInOpenDialog(string file)
        {
            var dialog = Retry.WhileNull(() => _window!.ModalWindows.FirstOrDefault(), Wait, TimeSpan.FromMilliseconds(200), throwOnTimeout: false).Result;
            Assert.True(dialog != null, "The Open dialog did not appear");
            // 1148 is the "File name" box of the common file dialog.
            var name = Retry.WhileNull(() => dialog!.FindFirstDescendant(cf => cf.ByAutomationId("1148")), Wait, throwOnTimeout: false).Result;
            Assert.True(name != null, "File name box not found in the Open dialog");
            var edit = name!.ControlType == FlaUI.Core.Definitions.ControlType.Edit ? name : name.FindFirstDescendant(cf => cf.ByControlType(FlaUI.Core.Definitions.ControlType.Edit));
            edit.AsTextBox().Text = file;
            edit.Focus();
            Keyboard.Type(VirtualKeyShort.ENTER);
            Retry.WhileTrue(() => _window!.ModalWindows.Length > 0, Wait, throwOnTimeout: false);
        }

        private string DrawPicture()
        {
            Directory.CreateDirectory(_dataDir + "-in");
            string file = Path.Combine(_dataDir + "-in", "ui-test.png");
            using (var bmp = new Bitmap(320, 200))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(70, 130, 180));
                g.FillRectangle(Brushes.DimGray, 0, 120, 320, 40);
                g.FillRectangle(Brushes.White, 20, 138, 60, 4);
                g.FillRectangle(Brushes.White, 130, 138, 60, 4);
                bmp.Save(file, ImageFormat.Png);
            }
            return file;
        }

        public void Dispose()
        {
            try { if (_app != null && !_app.HasExited) _app.Kill(); } catch { /* already gone */ }
            _app?.Dispose();
            _automation.Dispose();
            foreach (var d in new[] { _dataDir, _dataDir + "-in" })
                try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { /* temp */ }
        }
    }
}
