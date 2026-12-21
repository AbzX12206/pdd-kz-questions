using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using PddTest.App.Controls;
using PddTest.App.Services;
using PddTest.App.ViewModels;
using PddTest.Core.Common;
using PddTest.Core.Storage;

namespace PddTest.App
{
    /// <summary>
    /// Start-up: command line, logging, storage, DI, theme, then the question base is loaded in the background.
    /// Command line (for tests and CI): --data-dir DIR (instead of %APPDATA%\PDDTest), --screenshots OUTDIR, --theme Light|Dark|HighContrast.
    /// </summary>
    public partial class App : Application
    {
        private ServiceProvider? _services;
        private ILog _log = NullLog.Instance;
        private ProgressStore? _store;

        public static string? ScreenshotDir { get; private set; }
        public static string? PerfFile { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            string? dataDir = Arg(e.Args, "--data-dir");
            ScreenshotDir = Arg(e.Args, "--screenshots");
            PerfFile = Arg(e.Args, "--perf");
            string? theme = Arg(e.Args, "--theme");

            AppPaths paths;
            try
            {
                paths = dataDir != null ? new AppPaths(Path.GetFullPath(dataDir)) : AppPaths.ForCurrentUser();
                paths.EnsureCreated();
                _log = new FileLog(paths.LogsDir);
            }
            catch (Exception ex)
            {
                // Without a writable data folder nothing can be saved: say so and stop.
                MessageBox.Show(Loc.Get("S.Startup.NoDataFolder") + Environment.NewLine + ex.Message, Loc.Get("S.App.Title"), MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(2);
                return;
            }

            DispatcherUnhandledException += OnDispatcherException;
            AppDomain.CurrentDomain.UnhandledException += (_, a) => _log.Error("Unhandled exception", a.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (_, a) =>
            {
                _log.Error("Unobserved task exception", a.Exception);
                a.SetObserved();
            };
            _log.Info("Start " + AppState.AppVersion + (ScreenshotDir != null ? " (screenshots)" : ""));

            try
            {
                ProgressStore.InitSqlite();
                _store = ProgressStore.Open(paths.Database, paths.BackupsDir, _log);
            }
            catch (Exception ex)
            {
                _log.Error("Could not open progress.db", ex);
                MessageBox.Show(Loc.Get("S.Startup.NoDatabase") + Environment.NewLine + ex.Message, Loc.Get("S.App.Title"), MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(3);
                return;
            }

            string bundled = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
            var sc = new ServiceCollection();
            sc.AddSingleton(paths);
            sc.AddSingleton(_log);
            sc.AddSingleton(_store);
            sc.AddSingleton(sp => new AppState(paths, _log, _store, bundled, new WpfImageProcessor(_log)));
            sc.AddSingleton<ThemeService>();
            sc.AddSingleton<DialogService>();
            sc.AddSingleton<MediaActions>();
            sc.AddSingleton<MainViewModel>();
            sc.AddSingleton<MainWindow>();
            sc.AddTransient<HomeViewModel>();
            sc.AddTransient<ExamStartViewModel>();
            sc.AddTransient<PracticeSetupViewModel>();
            sc.AddTransient<QuizViewModel>();
            sc.AddTransient<ResultViewModel>();
            sc.AddTransient<ErrorsViewModel>();
            sc.AddTransient<FavoritesViewModel>();
            sc.AddTransient<SearchViewModel>();
            sc.AddTransient<StatsViewModel>();
            sc.AddTransient<MediaLibraryViewModel>();
            sc.AddTransient<SettingsViewModel>();
            sc.AddSingleton<EditorListViewModel>();
            sc.AddTransient<QuestionEditorViewModel>();
            sc.AddTransient<SignsViewModel>();
            sc.AddTransient<PddTextViewModel>();
            sc.AddTransient<FirstAidViewModel>();
            sc.AddTransient<SignQuizViewModel>();
            _services = sc.BuildServiceProvider();

            var state = _services.GetRequiredService<AppState>();
            var themes = _services.GetRequiredService<ThemeService>();
            var dialogs = _services.GetRequiredService<DialogService>();
            if (ScreenshotDir != null) dialogs.AutoAnswer = true;

            if (theme != null && Enum.TryParse<ThemeMode>(theme, true, out var forced))
            {
                var s = state.Settings.Clone();
                s.Theme = forced;
                state.SaveSettings(s);
            }
            // For UI tests: a short exam (5…200 questions, saved like any setting).
            if (int.TryParse(Arg(e.Args, "--exam-size"), out int examSize))
            {
                var s = state.Settings.Clone();
                s.ExamQuestionCount = examSize;
                state.SaveSettings(s);
            }
            themes.Apply(state.Settings);
            state.LowEndActive = ThemeService.IsLowEnd(state.Settings);
            ImageCache.Capacity = state.LowEndActive ? 60 : 300;

            VideoPlayer.DurationKnown += (mediaId, ms) =>
            {
                try { state.Store.UpdateMediaInfo(mediaId, ms, null, null); }
                catch (Exception ex) { _log.Error("Could not store video duration", ex); }
            };

            var window = _services.GetRequiredService<MainWindow>();
            MainWindow = window;
            window.Show();
            _ = LoadAsync(state, _services.GetRequiredService<MainViewModel>());
        }

        private async Task LoadAsync(AppState state, MainViewModel main)
        {
            try
            {
                var store = state.Store;
                var r = await Task.Run(() =>
                {
                    var result = state.LoadQuestions();
                    // A new or rebuilt database: re-link media files that are still on disk.
                    if (store.Recovery == StoreRecovery.CreatedNew && File.Exists(state.Paths.MediaIndex))
                    {
                        try
                        {
                            int n = state.Media.RestoreFromIndex();
                            if (n > 0) state.RefreshMediaSet();
                            _log.Info("Media restored from index: " + n);
                        }
                        catch (Exception ex) { _log.Error("Media index restore failed", ex); }
                    }
                    try
                    {
                        if (!BackupManager.HasBackupFor(state.Paths.BackupsDir, DateTime.Today))
                            BackupManager.Create(store, state.Paths.BackupsDir, DateTime.Now);
                    }
                    catch (Exception ex) { _log.Error("Daily backup failed", ex); }
                    return result;
                });

                if (!r.Success)
                {
                    main.LoadError = Loc.Get("S.Startup.NoQuestions." + r.Failure);
                    return;
                }
                if (store.Recovery == StoreRecovery.RestoredFromBackup)
                    main.ShowToast(Loc.Get("S.Startup.RestoredFromBackup"));
                else if (store.Recovery == StoreRecovery.CreatedNew && Directory.GetFiles(Path.GetDirectoryName(state.Paths.Database)!, "progress.db.corrupt-*").Length > 0)
                    main.ShowToast(Loc.Get("S.Startup.RecreatedDatabase"));

                await main.OnLoaded();

                if (ScreenshotDir != null)
                {
                    var runner = new ScreenshotRunner(_services!, ScreenshotDir, _log);
                    int code = await runner.Run();
                    Shutdown(code);
                }
                else if (PerfFile != null)
                {
                    int code = await new PerfRunner(_services!, PerfFile, _log).Run();
                    Shutdown(code);
                }
            }
            catch (Exception ex)
            {
                _log.Error("Start-up failed", ex);
                main.LoadError = Loc.Get("S.Startup.Failed");
                if (ScreenshotDir != null)
                {
                    ScreenshotRunner.WriteFatal(ScreenshotDir, ex);
                    Shutdown(4);
                }
            }
        }

        private void OnDispatcherException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            _log.Error("UI exception", e.Exception);
            if (ScreenshotDir != null)
            {
                ScreenshotRunner.WriteFatal(ScreenshotDir, e.Exception);
                e.Handled = true;
                Shutdown(5);
                return;
            }
            // Keep the app alive: show a calm message, the details go to the log.
            try { _services?.GetService<DialogService>()?.Error(Loc.Get("S.Error.Unexpected"), e.Exception); }
            catch { /* the dialog itself failed */ }
            e.Handled = true;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
                if (_services != null)
                {
                    var main = _services.GetService<MainViewModel>();
                    main?.CurrentPage?.OnNavigatedFrom(); // saves exam/marathon state and notes
                    var state = _services.GetService<AppState>();
                    state?.Media.WriteIndex();
                }
            }
            catch (Exception ex)
            {
                _log.Error("Shutdown save failed", ex);
            }
            _store?.Dispose();
            _log.Info("Exit " + e.ApplicationExitCode);
            base.OnExit(e);
        }

        private static string? Arg(string[] args, string name)
        {
            int i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
