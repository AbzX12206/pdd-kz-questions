using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using PddTest.App.ViewModels;
using PddTest.Core.Editing;
using PddTest.Core.Common;
using PddTest.Core.Options;
using PddTest.Core.Questions;
using PddTest.Core.Signs;
using PddTest.Core.Sessions;
using PddTest.Core.Storage;

namespace PddTest.App.Services
{
    /// <summary>
    /// CI mode (--screenshots DIR, always with --data-dir pointing at an empty temporary folder):
    /// fills the temporary database with demo progress, walks every screen in the three themes, at 150 % text and
    /// in the minimum window size and on small screens (1024×768, 1366×768 at 100 and 150 %), saves PNGs and writes problems (exceptions, binding and resource errors) to
    /// errors.txt. Exit code 0 = no problems. Demo images are drawn here; no third-party media is used.
    /// </summary>
    public sealed class ScreenshotRunner
    {
        private readonly IServiceProvider _sp;
        private readonly string _dir;
        private readonly ILog _log;
        private readonly AppState _state;
        private readonly MainViewModel _main;
        private readonly ThemeService _theme;
        private readonly MainWindow _window;
        private readonly List<string> _problems = new List<string>();
        private readonly List<string> _shots = new List<string>();
        private readonly List<string> _layout = new List<string>();
        private readonly ErrorListener _listener;
        private readonly List<long> _demoMedia = new List<long>();

        public ScreenshotRunner(IServiceProvider sp, string dir, ILog log)
        {
            _sp = sp;
            _dir = Path.GetFullPath(dir);
            _log = log;
            _state = sp.GetRequiredService<AppState>();
            _main = sp.GetRequiredService<MainViewModel>();
            _theme = sp.GetRequiredService<ThemeService>();
            _window = sp.GetRequiredService<MainWindow>();
            Directory.CreateDirectory(_dir);
            _listener = new ErrorListener(_problems);
            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Listeners.Add(_listener);
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
            PresentationTraceSources.ResourceDictionarySource.Listeners.Add(_listener);
            PresentationTraceSources.ResourceDictionarySource.Switch.Level = SourceLevels.Warning;
        }

        public static void WriteFatal(string dir, Exception ex)
        {
            try
            {
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "errors.txt"), "FATAL: " + ex + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // nothing else to do
            }
        }

        public async Task<int> Run()
        {
            try
            {
                _window.WindowState = WindowState.Normal;
                // The real window on the CI desktop (1024×768) must lie inside the work area.
                bool fits = _window.FitsWorkArea(out var fitInfo);
                _log.Info("Window on this screen: " + fitInfo);
                if (!fits) _problems.Add("Window does not fit the screen work area: " + fitInfo);
                _window.KeepWindowAsIs = true;
                // No hover effects from wherever the mouse pointer happens to be on the CI desktop.
                ((FrameworkElement)_window.Content).IsHitTestVisible = false;
                SetSize(1280, 760);
                await Seed();
                await ShotSignsReal();
                SeedSignsDemo();

                foreach (var theme in new[] { ThemeMode.Light, ThemeMode.Dark, ThemeMode.HighContrast })
                {
                    SetTheme(theme, 100);
                    string t = theme.ToString().ToLowerInvariant();
                    await Shot(t, "01-home", () => _main.NavigateSection(Section.Home));
                    await Shot(t, "02-exam-start", () => _main.NavigateSection(Section.Exam));
                    await ShotExam(t);
                    await ShotPractice(t);
                    await Shot(t, "07-practice-setup", () => _main.NavigateSection(Section.Practice));
                    await Shot(t, "08-errors", () => _main.NavigateSection(Section.Errors));
                    await Shot(t, "09-favorites", () => _main.NavigateSection(Section.Favorites));
                    await Shot(t, "10-search", async () =>
                    {
                        var vm = await _main.Navigate<SearchViewModel>();
                        vm.Query = "басып озу";
                        await Task.Delay(600); // debounce
                    });
                    await Shot(t, "11-stats", () => _main.NavigateSection(Section.Stats));
                    await Shot(t, "12-media", () => _main.NavigateSection(Section.Media));
                    await Shot(t, "13-media-no-image", async () =>
                    {
                        var vm = await _main.Navigate<MediaLibraryViewModel>();
                        vm.Tab = 1;
                    });
                    await Shot(t, "14-settings", () => _main.NavigateSection(Section.Settings));
                    await Shot(t, "15-keyboard-help", async () =>
                    {
                        await _main.NavigateSection(Section.Home);
                        _main.ShowKeyboardHelpCommand.Execute(null);
                    });
                    _main.CloseOverlaysCommand.Execute(null);
                    await ShotEditor(t);
                    await ShotSigns(t);
                    await ShotPddText(t);
                    await ShotFirstAid(t);
                    await ShotScene(t);
                    await ShotFigures(t);
                }

                // Large text (150 %), light theme.
                SetTheme(ThemeMode.Light, 150);
                await Shot("scale150", "01-home", () => _main.NavigateSection(Section.Home));
                await ShotPractice("scale150");
                await Shot("scale150", "14-settings", () => _main.NavigateSection(Section.Settings));
                await ShotSigns("scale150");
                await ShotPddText("scale150");
                // A question with a drawn scene at 150 % in all three themes.
                foreach (var theme in new[] { ThemeMode.Light, ThemeMode.Dark, ThemeMode.HighContrast })
                {
                    SetTheme(theme, 150);
                    await ShotScene(theme == ThemeMode.Light ? "scale150" : "scale150-" + theme.ToString().ToLowerInvariant());
                    await ShotFigures(theme == ThemeMode.Light ? "scale150" : "scale150-" + theme.ToString().ToLowerInvariant());
                }
                SetTheme(ThemeMode.Light, 150);

                // Minimum window size, collapsed navigation.
                SetTheme(ThemeMode.Light, 100);
                SetSize(960, 600);
                await ShotPractice("narrow");
                await ShotFigures("narrow");
                await Shot("narrow", "01-home", () => _main.NavigateSection(Section.Home));
                if (!_main.NavCollapsed) _main.ToggleNavCommand.Execute(null);
                await Shot("narrow", "01-home-nav-collapsed", () => _main.NavigateSection(Section.Home));
                await ShotExam("narrow-nav-collapsed");
                _main.ToggleNavCommand.Execute(null);

                // Common small screens: the client area of the window as FitToWorkArea places it
                // (taskbar excluded, Windows scale applied). Below the minimum size the content scrolls.
                var frame = WorkArea.FrameDip(_window.Handle, _window.Scale);
                foreach (var (name, sw, sh, scale, taskbar) in new[]
                {
                    ("screen-1024x768", 1024, 768, 1.0, 40),
                    ("screen-1366x768", 1366, 768, 1.0, 40),
                    ("screen-1366x768-150", 1366, 768, 1.5, 60),
                })
                {
                    var work = WindowFit.WorkAreaToDip(0, 0, sw, sh - taskbar, scale);
                    var fit = WindowFit.Fit(work, new DipRect(double.NaN, double.NaN, 1280, 800));
                    if (!work.Contains(fit.Window)) _problems.Add(name + ": window " + fit.Window + " outside work area " + work);
                    SetSize(Math.Floor(fit.Window.Width - frame.Width), Math.Floor(fit.Window.Height - frame.Height));
                    _log.Info(name + ": work area " + work + ", window " + fit.Window + ", frame " + frame);
                    await Shot(name, "01-home", () => _main.NavigateSection(Section.Home));
                    await ShotExam(name);
                    await Shot(name, "14-settings", () => _main.NavigateSection(Section.Settings));
                }
            }
            catch (Exception ex)
            {
                _problems.Add("EXCEPTION: " + ex);
                _log.Error("Screenshot run failed", ex);
            }

            var missingTopics = _state.Topics.Missing(_state.Bank).ToList();
            if (missingTopics.Count > 0) _problems.Add("Topics without a Kazakh name: " + missingTopics.Count);

            File.WriteAllLines(Path.Combine(_dir, "index.txt"), _shots, Encoding.UTF8);
            File.WriteAllLines(Path.Combine(_dir, "layout.txt"), _layout.Distinct(), Encoding.UTF8);
            var distinct = _problems.Distinct().ToList();
            File.WriteAllLines(Path.Combine(_dir, "errors.txt"), distinct, Encoding.UTF8);
            _log.Info("Screenshots: " + _shots.Count + ", problems: " + distinct.Count);
            return distinct.Count == 0 && _shots.Count > 0 ? 0 : 1;
        }

        // ---------- screens with sessions ----------

        private async Task ShotExam(string t)
        {
            var exam = _state.Study.CreateExam(_state.QuestionsWithPicture);
            // Show the media layout: give the third question a demo image if no question of this exam has one.
            if (_demoMedia.Count > 0 && exam.Items.Count > 2 && !exam.Items.Any(i => _state.QuestionsWithMedia.Contains(i.Question.Id)))
            {
                _state.Media.Link(exam.Items[2].Question.Id, _demoMedia[0], "Демо сурет");
                _state.RefreshMediaSet();
            }
            var quiz = await _main.StartQuiz(exam);
            // Answer a few, flag one, stop on a question that has a demo image if there is one.
            for (int i = 0; i < Math.Min(6, exam.Items.Count); i++)
            {
                quiz.JumpTo(i);
                quiz.SelectIndex(i % Math.Max(1, exam.Items[i].Question.Options.Count));
            }
            quiz.JumpTo(1);
            quiz.ToggleFlagCommand.Execute(null);
            int withMedia = Enumerable.Range(0, exam.Items.Count).FirstOrDefault(i => _state.QuestionsWithMedia.Contains(exam.Items[i].Question.Id));
            quiz.JumpTo(withMedia);
            await Shot(t, "03-exam-question", () => Task.CompletedTask);

            // Finish: result screen with topics and mistakes.
            for (int i = 0; i < exam.Items.Count; i++)
            {
                quiz.JumpTo(i);
                var it = exam.Items[i];
                if (!it.IsAnswered) quiz.SelectIndex(i % 7 == 0 ? (it.Order.CorrectDisplay + 1) % it.Question.Options.Count : it.Order.CorrectDisplay);
            }
            await Shot(t, "04-exam-result", () => quiz.FinishCommand.ExecuteAsync(null));
        }

        private async Task ShotPractice(string t)
        {
            var practice = _state.Study.CreatePractice(_state.Bank.Topics, new[] { 1, 2, 3 }, shuffleQuestions: false, limit: 20);
            var quiz = await _main.StartQuiz(practice);
            await Shot(t, "05-practice-question", () => Task.CompletedTask);
            var it = practice.Current!;
            int wrong = (it.Order.CorrectDisplay + 1) % it.Question.Options.Count;
            quiz.SelectIndex(wrong);
            await Shot(t, "06-practice-feedback", () => Task.CompletedTask);
        }

        // ---------- signs ----------

        /// <summary>The real catalog as shipped: honest states when no sign is verified yet.</summary>
        private async Task ShotSignsReal()
        {
            SetTheme(ThemeMode.Light, 100);
            _shots.Add("# signs-real: data/signs.json as shipped (" + _state.Signs.Usable.Count() + " verified)");
            await Shot("signs-real", "19-signs", () => _main.Navigate<SignsViewModel>(vm => vm.SelectKey = "sign:3.24"));
            await Shot("signs-real", "21-signquiz-setup", () => _main.Navigate<SignQuizViewModel>(vm => vm.Configure(SignQuizStart.Practice)));
        }

        /// <summary>
        /// Layout data only: every sign that has a drawing counts as verified, so that the screens with pictures
        /// can be checked before the human comparison with the official images is done. Never written to disk.
        /// </summary>
        private void SeedSignsDemo()
        {
            var demo = new SignCatalog(_state.Signs.All.Select(r => new SignRecord
            {
                Code = r.Code, Kind = r.Kind, GroupKey = r.GroupKey, GroupName = r.GroupName, Name = r.Name,
                NameFromCode = r.NameFromCode, Description = r.Description, RuleRef = r.RuleRef, Svg = r.Svg, Image = r.Image, ImageFormat = r.ImageFormat,
                Source = r.Source, Verified = r.HasPicture, Variants = r.Variants,
            }));
            _state.UseSignsForScreenshots(demo);
            _shots.Add("# from here on: DEMO sign catalog, every drawn sign treated as verified (layout check only)");
            var rnd = new Random(11);
            var tasks = _state.SignStudy.CreatePractice(4, 12);
            foreach (var task in tasks)
            {
                int pick = rnd.NextDouble() < 0.7 ? task.CorrectIndex : (task.CorrectIndex + 1) % task.Options.Count;
                _state.SignStudy.Answer(task, pick);
            }
        }

        private async Task ShotSigns(string t)
        {
            var cat = _state.Signs;
            await Shot(t, "19-signs", () => _main.Navigate<SignsViewModel>(vm => vm.SelectKey = "sign:3.24"));
            await Shot(t, "20-signs-markings", async () =>
            {
                var vm = await _main.Navigate<SignsViewModel>(v => v.SelectKey = "marking:1.14.1");
                vm.Filter = SignFilter.Markings;
            });
            await Shot(t, "21-signquiz-setup", () => _main.Navigate<SignQuizViewModel>(vm => vm.Configure(SignQuizStart.Practice)));

            var rnd = new Random(5);
            var a = cat.Find(SignKind.Sign, "3.24");
            var b = cat.Find(SignKind.Sign, "4.1.1");
            var t1 = a == null ? null : SignQuizBuilder.Build(cat, a, SignTaskType.PictureToName, 4, rnd);
            var t2 = b == null ? null : SignQuizBuilder.Build(cat, b, SignTaskType.NameToPicture, 6, rnd);
            if (t1 == null || t2 == null)
            {
                _problems.Add("Sign quiz screenshots: no task could be built for 3.24 or 4.1.1");
                return;
            }
            var quiz = await _main.Navigate<SignQuizViewModel>(vm => vm.Configure(SignQuizStart.Practice));
            quiz.StartWith(new[] { t1, t2 });
            await Shot(t, "22-signquiz-picture", () => Task.CompletedTask);
            await Shot(t, "23-signquiz-picture-wrong", () =>
            {
                quiz.ChooseCommand.Execute(quiz.Options[(t1.CorrectIndex + 1) % t1.Options.Count]);
                return Task.CompletedTask;
            });
            await Shot(t, "24-signquiz-names", () =>
            {
                quiz.NextCommand.Execute(null);
                return Task.CompletedTask;
            });
            await Shot(t, "25-signquiz-names-right", () =>
            {
                quiz.ChooseCommand.Execute(quiz.Options[t2.CorrectIndex]);
                return Task.CompletedTask;
            });

            // A question whose sign is shown automatically (no user media).
            var q = _state.Bank.OkQuestions.FirstOrDefault(x => !_state.QuestionsWithMedia.Contains(x.Id)
                && _state.SignPicturesFor(x, false).Count > 0 && x.SignCodes.Count > 1)
                ?? _state.Bank.OkQuestions.FirstOrDefault(x => !_state.QuestionsWithMedia.Contains(x.Id) && _state.SignPicturesFor(x, false).Count > 0);
            if (q == null)
            {
                _problems.Add("No question with a sign picture for the screenshot");
                return;
            }
            await Shot(t, "26-question-sign", () => _main.StartQuiz(_state.Study.CreateFromQuestions(QuizMode.Search, new[] { q }, 0)));

            // A question that shows the second official picture of its sign.
            var qv = _state.Bank.OkQuestions.FirstOrDefault(x => _state.Signs.ForQuestion(x).Any(r => r.ForPicture(x.Id) != r));
            var variant = qv == null ? null : _state.SignPicturesFor(qv, false).FirstOrDefault(r => r.Variants.Any(v => v.Image == r.Image));
            if (qv == null || variant == null || _state.SignImages.Get(variant) == null)
            {
                _problems.Add("The second picture of a sign is not shown with its question");
                return;
            }
            await Shot(t, "26b-question-sign-variant", () => _main.StartQuiz(_state.Study.CreateFromQuestions(QuizMode.Search, new[] { qv }, 0)));
        }

        /// <summary>«ПДД мәтіні»: contents with a bookmark, search, a point opened from a question, a reference that is not in the text.</summary>
        private async Task ShotPddText(string t)
        {
            await Shot(t, "27-pdd-toc", async () =>
            {
                var vm = await _main.Navigate<PddTextViewModel>();
                if (vm.Blocks.Count < 1000) _problems.Add("PDD text: only " + vm.Blocks.Count + " blocks");
                vm.ShowToc = true;
                vm.GoToText = "10";
                vm.GoToCommand.Execute(null);
                await Settle();
                if (!vm.CurrentBookmarked) vm.ToggleBookmarkCommand.Execute(null);
                vm.GoToText = "";
            });
            await Shot(t, "28-pdd-search", async () =>
            {
                _main.HideToastCommand.Execute(null);
                var vm = await _main.Navigate<PddTextViewModel>(v => v.OpenSearch("басып озу"));
                if (!vm.HasHits) _problems.Add("PDD text: no matches for «басып озу»");
                vm.NextHitCommand.Execute(null);
            });
            var q = _state.Bank.OkQuestions.FirstOrDefault(x => x.Id == "obshchie-001" && !string.IsNullOrWhiteSpace(x.RuleRef))
                ?? _state.Bank.OkQuestions.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.RuleRef) && x.RuleRef.Contains(")"));
            if (q == null)
            {
                _problems.Add("PDD text: no question with a rule_ref");
                return;
            }
            await Shot(t, "29-pdd-from-question", async () =>
            {
                var quiz = await _main.StartQuiz(_state.Study.CreateFromQuestions(QuizMode.Search, new[] { q }, 0));
                await quiz.OpenRuleCommand.ExecuteAsync(null);
                if (_main.CurrentPage is PddTextViewModel vm)
                {
                    if (vm.HasMessage) _problems.Add("PDD text: rule_ref «" + q.RuleRef + "» of " + q.Id + ": " + vm.Message);
                }
                else _problems.Add("PDD text: the rule_ref link of " + q.Id + " did not open the text");
            });
            await Shot(t, "30-pdd-not-found", async () =>
            {
                var vm = await _main.Navigate<PddTextViewModel>(v => v.OpenRef("999-тармақ"));
                if (!vm.HasMessage || !vm.ShowToc) _problems.Add("PDD text: a missing point gave no message or no contents");
            });
        }

        /// <summary>«Алғашқы көмек»: the topic screen with its note, and a first aid question whose source is shown as text.</summary>
        private async Task ShotFirstAid(string t)
        {
            await Shot(t, "31-first-aid", async () =>
            {
                var vm = await _main.Navigate<FirstAidViewModel>();
                if (!vm.CanStart) _problems.Add("First aid: the topic has no questions");
            });
            var q = _state.Bank.OkQuestions.FirstOrDefault(x => x.Topic == PddTest.Core.Questions.FirstAid.Topic);
            if (q == null)
            {
                _problems.Add("First aid: no question for the screenshot");
                return;
            }
            await Shot(t, "32-first-aid-feedback", async () =>
            {
                var session = _state.Study.CreatePractice(new[] { q.Topic }, new[] { 1, 2, 3 }, shuffleQuestions: false, limit: 1);
                var quiz = await _main.StartQuiz(session);
                quiz.SelectIndex(session.Current!.Order.CorrectDisplay);
                await Settle();
                if (string.IsNullOrEmpty(quiz.SourceRefText) || !string.IsNullOrEmpty(quiz.RuleRefText))
                    _problems.Add("First aid: the source of " + session.Current.Question.Id + " is not shown as text");
            });
        }

        /// <summary>A question with a verified scene of the road situation (no media of the user's own), before and after the answer.</summary>
        private async Task ShotScene(string t)
        {
            var q = _state.Bank.OkQuestions.FirstOrDefault(x => x.Id == "perekrestki-100" && _state.SceneFor(x) != null && !_state.QuestionsWithMedia.Contains(x.Id))
                ?? _state.Bank.OkQuestions.FirstOrDefault(x => _state.SceneFor(x) != null && !_state.QuestionsWithMedia.Contains(x.Id));
            if (q == null)
            {
                _problems.Add("Scenes: no question with a verified scene");
                return;
            }
            QuizViewModel? quiz = null;
            var session = _state.Study.CreateFromQuestions(QuizMode.Search, new[] { q }, 0);
            await Shot(t, "33-question-scene", async () =>
            {
                quiz = await _main.StartQuiz(session);
                await Settle();
                if (!quiz.ShowScene) _problems.Add("Scenes: the scene of " + q.Id + " is not shown");
                if (quiz.ShowNoImageBanner) _problems.Add("Scenes: " + q.Id + " still shows the no-picture banner");
            });
            if (quiz == null) return;
            await Shot(t, "34-question-scene-answered", async () =>
            {
                quiz.SelectIndex(session.Current!.Order.CorrectDisplay);
                await Settle();
            });

            // A scene with a traffic light and an additional section (0.5.0-pre2).
            var lq = _state.Bank.OkQuestions.FirstOrDefault(x => x.Id == "svetofor-021" && _state.SceneFor(x) != null && !_state.QuestionsWithMedia.Contains(x.Id));
            if (lq == null)
            {
                _problems.Add("Scenes: svetofor-021 has no verified scene");
                return;
            }
            var lsession = _state.Study.CreateFromQuestions(QuizMode.Search, new[] { lq }, 0);
            await Shot(t, "35-question-scene-light", async () =>
            {
                var lquiz = await _main.StartQuiz(lsession);
                await Settle();
                if (!lquiz.ShowScene) _problems.Add("Scenes: the scene of " + lq.Id + " is not shown");
            });
        }

        /// <summary>«Қай суретте…» questions (0.5.0-pre3): one picture with numbered panels, and separate numbered
        /// figures beside each other; the options keep their order (shuffle_options false).</summary>
        private async Task ShotFigures(string t)
        {
            var pq = _state.Bank.OkQuestions.FirstOrDefault(x => x.Id == "obshchie-058" && _state.SceneFor(x) != null && !_state.QuestionsWithMedia.Contains(x.Id))
                ?? _state.Bank.OkQuestions.FirstOrDefault(x => !x.ShuffleOptions && x.Figures.Count == 0 && _state.SceneFor(x) != null && !_state.QuestionsWithMedia.Contains(x.Id));
            var fq = _state.Bank.OkQuestions.FirstOrDefault(x => x.Figures.Count > 0 && _state.FiguresFor(x).Count == x.Figures.Count && !_state.QuestionsWithMedia.Contains(x.Id));
            if (pq == null) _problems.Add("Figures: no verified question with panels");
            if (fq == null) _problems.Add("Figures: no verified question with figures");
            if (pq != null)
            {
                var session = _state.Study.CreateFromQuestions(QuizMode.Search, new[] { pq }, 0);
                await Shot(t, "37-question-panels", async () =>
                {
                    var quiz = await _main.StartQuiz(session);
                    await Settle();
                    if (!quiz.ShowScene) _problems.Add("Figures: the panels of " + pq.Id + " are not shown");
                    CheckFixedOrder(session.Current!.Order, pq);
                });
            }
            if (fq != null)
            {
                QuizViewModel? quiz = null;
                var session = _state.Study.CreateFromQuestions(QuizMode.Search, new[] { fq }, 0);
                await Shot(t, "38-question-figures", async () =>
                {
                    quiz = await _main.StartQuiz(session);
                    await Settle();
                    if (!quiz.ShowFigures || quiz.Figures.Count != fq.Figures.Count) _problems.Add("Figures: the figures of " + fq.Id + " are not shown");
                    CheckFixedOrder(session.Current!.Order, fq);
                });
                if (quiz != null)
                    await Shot(t, "39-question-figures-answered", async () =>
                    {
                        quiz.SelectIndex(session.Current!.Order.CorrectDisplay);
                        await Settle();
                    });
            }
        }

        private void CheckFixedOrder(OptionOrder order, Question q)
        {
            for (int i = 0; i < order.Order.Count; i++)
                if (order.Order[i] != i)
                {
                    _problems.Add("Figures: the options of " + q.Id + " were shuffled");
                    return;
                }
        }

        // ---------- capture ----------

        private async Task Shot(string group, string name, Func<Task> action)
        {
            int before = _problems.Count;
            try
            {
                await action();
                await Settle();
                if (_main.CurrentPage?.ErrorText != null) _problems.Add(group + "/" + name + ": page error: " + _main.CurrentPage.ErrorText);
                if (_main.LoadError != null) _problems.Add(group + "/" + name + ": load error: " + _main.LoadError);
                string dir = Path.Combine(_dir, group);
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, name + ".png");
                Save(file);
                _shots.Add(group + "/" + name + ".png");
                FindClippedText(group + "/" + name);
            }
            catch (Exception ex)
            {
                _problems.Add(group + "/" + name + ": " + ex.GetType().Name + ": " + ex.Message);
                _log.Error("Screenshot " + group + "/" + name, ex);
            }
            for (int i = before; i < _problems.Count; i++)
                if (!_problems[i].StartsWith(group + "/", StringComparison.Ordinal)) _problems[i] = group + "/" + name + ": " + _problems[i];
        }

        private async Task Settle()
        {
            // Let async page loads, bindings and the 120 ms fade finish.
            for (int i = 0; i < 3; i++)
            {
                await Task.Delay(250);
                await _window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            }
            _window.UpdateLayout();
        }

        private void Save(string file)
        {
            var root = (FrameworkElement)_window.Content;
            int w = (int)Math.Ceiling(root.Width);
            int h = (int)Math.Ceiling(root.Height);
            // The window is clamped to the CI screen (1024 px wide), so the window arranges the root
            // into a smaller slot and WPF clips it there. Arrange it again into its full size: no clip.
            root.Measure(new Size(w, h));
            root.Arrange(new Rect(0, 0, w, h));
            var bmp = new RenderTargetBitmap(Math.Max(1, w), Math.Max(1, h), 96, 96, PixelFormats.Pbgra32);
            // Background first (the root grid itself is transparent), then the root at 1:1.
            var bg = new DrawingVisual();
            using (var dc = bg.RenderOpen())
                dc.DrawRectangle((Brush)_window.FindResource("Brush.Bg"), null, new Rect(0, 0, w, h));
            bmp.Render(bg);
            bmp.Render(root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(file)) enc.Save(fs);
        }

        /// <summary>
        /// Layout warnings (layout.txt): single-line text that is cut or shortened with "…",
        /// and text that ends outside the visible part of its window. Does not fail the run.
        /// </summary>
        private void FindClippedText(string shot)
        {
            var root = (FrameworkElement)_window.Content;
            void Walk(DependencyObject d)
            {
                if (d is UIElement u && !u.IsVisible) return;
                if (d is TextBlock tb && tb.ActualWidth > 0 && !string.IsNullOrEmpty(tb.Text) && tb.TextWrapping == TextWrapping.NoWrap)
                {
                    var ft = new FormattedText(tb.Text, CultureInfo.CurrentUICulture, tb.FlowDirection,
                        new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, Brushes.Black, 1.0);
                    double need = ft.WidthIncludingTrailingWhitespace + tb.Padding.Left + tb.Padding.Right;
                    if (need > tb.ActualWidth + 1.5 && !InsideHorizontalScroll(tb))
                        _layout.Add(shot + ": cut text \"" + Short(tb.Text) + "\" (" + Math.Round(need) + " > " + Math.Round(tb.ActualWidth) + " px)");
                }
                if (d is System.Windows.Controls.Primitives.Thumb th && th.TemplatedParent is System.Windows.Controls.Primitives.ScrollBar sb && th.ActualHeight > 0)
                {
                    // Visible length of the thumb (2 px margin on each side) must stay at least 32 px.
                    double len = (sb.Orientation == Orientation.Vertical ? th.ActualHeight : th.ActualWidth) - 4;
                    double track = sb.Orientation == Orientation.Vertical ? sb.ActualHeight : sb.ActualWidth;
                    if (len < 32 - 0.5 && track >= 40) _problems.Add(shot + ": scroll thumb " + Math.Round(len) + " px (minimum 32)");
                }
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) Walk(VisualTreeHelper.GetChild(d, i));
            }
            try { Walk(root); }
            catch (Exception ex) { _log.Error("Layout check failed", ex); }
        }

        private static bool InsideHorizontalScroll(DependencyObject d)
        {
            for (var p = VisualTreeHelper.GetParent(d); p != null; p = VisualTreeHelper.GetParent(p))
                if (p is System.Windows.Controls.ScrollViewer sv && sv.Name != "ShellScroll" && sv.ComputedHorizontalScrollBarVisibility == Visibility.Visible) return true;
            return false;
        }

        private static string Short(string s) => s.Length > 60 ? s.Substring(0, 60) + "…" : s;

        /// <summary>
        /// Client area size. The CI desktop is only 1024×768 and Windows clamps the window to it,
        /// so the root element gets the exact size and is rendered at 1:1 (see Save).
        /// </summary>
        private void SetSize(double w, double h)
        {
            _window.Left = 0;
            _window.Top = 0;
            var root = (FrameworkElement)_window.Content;
            root.Width = w;
            root.Height = h;
            root.HorizontalAlignment = HorizontalAlignment.Left;
            root.VerticalAlignment = VerticalAlignment.Top;
            _window.ShellScroll.ScrollToHome();
        }

        private void SetTheme(ThemeMode theme, int scale)
        {
            var s = _state.Settings.Clone();
            s.Theme = theme;
            s.TextScale = scale;
            s.Animations = false;
            _state.SaveSettings(s);
            _theme.Apply(_state.Settings);
        }

        // ---------- demo data ----------

        private async Task Seed()
        {
            await Task.Run(() =>
            {
                var bank = _state.Bank;
                var rnd = new Random(7);

                // Practice answers over several days are not possible with the real clock; answers from today are enough for the charts.
                var practice = _state.Study.CreatePractice(bank.Topics, new[] { 1, 2, 3 }, shuffleQuestions: true, limit: 160);
                for (int n = 0; n < practice.Items.Count; n++)
                {
                    practice.GoTo(n);
                    var item = practice.Items[n];
                    bool right = rnd.NextDouble() < 0.78;
                    int pick = right ? item.Order.CorrectDisplay : (item.Order.CorrectDisplay + 1) % item.Question.Options.Count;
                    var outcome = practice.Answer(pick);
                    if (outcome != null) _state.Study.OnAnswered(practice, outcome);
                }

                // Two finished exams for the history.
                for (int e = 0; e < 2; e++)
                {
                    var exam = _state.Study.CreateExam(_state.QuestionsWithPicture);
                    for (int i = 0; i < exam.Items.Count; i++)
                    {
                        exam.GoTo(i);
                        var it = exam.Items[i];
                        bool right = rnd.NextDouble() < (e == 0 ? 0.8 : 0.93);
                        var o = exam.Answer(right ? it.Order.CorrectDisplay : (it.Order.CorrectDisplay + 1) % it.Question.Options.Count);
                        if (o != null) _state.Study.OnAnswered(exam, o);
                    }
                    _state.Study.FinishExam(exam);
                }

                // Favourites and a note.
                foreach (var q in bank.OkQuestions.Take(5)) _state.Store.SetFavorite(q.Id, true);
                var first = bank.OkQuestions.FirstOrDefault();
                if (first != null) _state.Store.SetNote(first.Id, "Демо жазба");
            });

            // Demo images (drawn here) linked to the first questions that need an image.
            var targets = _state.Bank.OkQuestions.Where(q => q.NeedsImage).Take(3).ToList();
            string tmp = Path.Combine(Path.GetTempPath(), "pddtest-demo-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            for (int i = 0; i < targets.Count; i++)
            {
                string f = Path.Combine(tmp, "demo" + (i + 1) + ".png");
                DrawDemoImage(f, i);
                var r = _state.Media.Import(f, _state.MaxMediaBytes);
                if (r.Item != null)
                {
                    _state.Media.Link(targets[i].Id, r.Item.Id, "Демо сурет " + (i + 1));
                    _demoMedia.Add(r.Item.Id);
                }
                else _problems.Add("seed: demo image import failed: " + r.Status + " " + r.Detail);
            }
            _state.RefreshMediaSet();
            try { Directory.Delete(tmp, true); } catch { /* temp */ }
            SeedEdits();
        }

        /// <summary>
        /// Editor demo, only in the temporary data folder of this run: one modified question (top of the list), one hidden,
        /// one own question copied from a question with a pinned option ("барлығы дұрыс" …).
        /// </summary>
        private void SeedEdits()
        {
            try
            {
                var ok = _state.Bank.OkQuestions.ToList();
                if (ok.Count < 3) { _problems.Add("seed: too few questions for the editor demo"); return; }
                var modified = QuestionDraft.From(ok[0]);
                modified.Text = modified.Text.TrimEnd() + " (түзетілген)";
                _state.Edits.Save(modified, _state.Merged);
                _state.Edits.SetHidden(ok[1].Id, true);
                var pinnedSource = ok.FirstOrDefault(q => q.Options.Any(o => _state.Shuffler.IsPinned(o))) ?? ok[2];
                var own = QuestionDraft.From(pinnedSource);
                own.Id = "";
                _demoOwnSource = pinnedSource;
                _state.Edits.Save(own, _state.Merged);
                _demoOwnId = own.Id;
                _state.RefreshEdits();
            }
            catch (Exception ex)
            {
                _problems.Add("seed: editor demo failed: " + ex.Message);
            }
        }

        private Question? _demoOwnSource;
        private string _demoOwnId = "";

        /// <summary>Editor: list, form with errors, form with preview.</summary>
        private async Task ShotEditor(string t)
        {
            await Shot(t, "16-editor-list", () => _main.NavigateSection(Section.Editor));
            await Shot(t, "17-editor-form-errors", async () =>
            {
                var src = _demoOwnSource ?? _state.Bank.OkQuestions.First();
                string pinned = src.Options.FirstOrDefault(o => _state.Shuffler.IsPinned(o)) ?? src.Options[src.Options.Count - 1];
                string other = src.Options.First(o => !_state.Shuffler.IsPinned(o));
                var vm = await _main.Navigate<QuestionEditorViewModel>(e => e.Init(null, null, () => _main.NavigateSection(Section.Editor)));
                vm.SetDraftForDemo(new QuestionDraft
                {
                    Topic = src.Topic,
                    Text = "",
                    Options = new List<string> { pinned, other, other },
                    Correct = -1,
                    Difficulty = 2,
                });
            });
            await Shot(t, "18-editor-form-preview", async () =>
            {
                var own = _state.Merged.All.Find(_demoOwnId) ?? _state.Bank.OkQuestions.First();
                await _main.Navigate<QuestionEditorViewModel>(e => e.Init(own, null, () => _main.NavigateSection(Section.Editor)));
            });
        }

        /// <summary>A simple original schematic (road, cars) so the media layout can be checked.</summary>
        private static void DrawDemoImage(string file, int variant)
        {
            const int W = 960, H = 600;
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x8F, 0xBF, 0x7A)), null, new Rect(0, 0, W, H));
                var asphalt = new SolidColorBrush(Color.FromRgb(0x55, 0x5A, 0x60));
                dc.DrawRectangle(asphalt, null, new Rect(0, 220, W, 160));
                if (variant != 1) dc.DrawRectangle(asphalt, null, new Rect(400, 0, 160, H));
                var dash = new Pen(Brushes.White, 6) { DashStyle = new DashStyle(new double[] { 4, 4 }, 0) };
                dc.DrawLine(dash, new Point(0, 300), new Point(W, 300));
                if (variant != 1) dc.DrawLine(dash, new Point(480, 0), new Point(480, H));
                var colors = new[] { Colors.Firebrick, Colors.RoyalBlue, Colors.Goldenrod };
                for (int i = 0; i < 2 + variant % 2; i++)
                {
                    var b = new SolidColorBrush(colors[(i + variant) % colors.Length]);
                    double x = 120 + i * 260, y = i % 2 == 0 ? 240 : 312;
                    dc.DrawRoundedRectangle(b, new Pen(Brushes.Black, 2), new Rect(x, y, 110, 52), 10, 10);
                    var ft = new FormattedText(((char)('A' + i)).ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface("Arial"), 30, Brushes.White, 1.0);
                    dc.DrawText(ft, new Point(x + 44, y + 8));
                }
            }
            var bmp = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(v);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(file)) enc.Save(fs);
        }

        /// <summary>Collects WPF binding and resource warnings.</summary>
        private sealed class ErrorListener : TraceListener
        {
            private readonly List<string> _sink;
            private readonly StringBuilder _line = new StringBuilder();

            public ErrorListener(List<string> sink)
            {
                _sink = sink;
            }

            public override void Write(string? message) => _line.Append(message);

            public override void WriteLine(string? message)
            {
                _line.Append(message);
                var text = _line.ToString();
                _line.Clear();
                // Cosmetic warnings that are expected while templates are torn down.
                if (text.Contains("Cannot find source for binding with reference 'RelativeSource FindAncestor") && text.Contains("DataItem=null")) return;
                lock (_sink) _sink.Add("WPF: " + text);
            }
        }
    }
}
