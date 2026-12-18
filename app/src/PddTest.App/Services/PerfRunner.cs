using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using PddTest.App.ViewModels;
using PddTest.Core.Common;

namespace PddTest.App.Services
{
    /// <summary>
    /// "--perf FILE": the measurements of ТЗ section 10 on the machine it runs on — start-up time (process start to the
    /// first rendered home page with the base loaded), idle memory, and switching questions (command to rendered frame).
    /// Writes a few "key: value" lines to FILE and closes the app. No network, nothing leaves the computer.
    /// </summary>
    public sealed class PerfRunner
    {
        private readonly AppState _state;
        private readonly MainViewModel _main;
        private readonly string _file;
        private readonly ILog _log;

        public PerfRunner(IServiceProvider sp, string file, ILog log)
        {
            _state = sp.GetRequiredService<AppState>();
            _main = sp.GetRequiredService<MainViewModel>();
            _file = Path.GetFullPath(file);
            _log = log;
        }

        public async Task<int> Run()
        {
            var lines = new List<string>();
            try
            {
                await Rendered();
                var proc = Process.GetCurrentProcess();
                double startMs = (DateTime.Now - proc.StartTime).TotalMilliseconds;
                lines.Add("startup_ms: " + F(startMs));
                lines.Add("questions: " + _state.Bank.Count.ToString(CultureInfo.InvariantCulture));

                // Idle: home page, a few seconds, after a full collection.
                await Task.Delay(3000);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                await Task.Delay(500);
                proc.Refresh();
                lines.Add("idle_working_set_mb: " + F(proc.WorkingSet64 / 1048576.0));
                lines.Add("idle_private_mb: " + F(proc.PrivateMemorySize64 / 1048576.0));
                lines.Add("idle_managed_mb: " + F(GC.GetTotalMemory(false) / 1048576.0));

                // Switching questions in a practice session: "Next" until the new question is rendered.
                var practice = _state.Study.CreatePractice(_state.Bank.Topics, new[] { 1, 2, 3 }, shuffleQuestions: true, limit: 61);
                var quiz = await _main.StartQuiz(practice);
                await Rendered();
                var times = new List<double>();
                var sw = new Stopwatch();
                for (int i = 0; i < 60 && quiz.NextCommand.CanExecute(null); i++)
                {
                    sw.Restart();
                    quiz.NextCommand.Execute(null);
                    await Rendered();
                    sw.Stop();
                    times.Add(sw.Elapsed.TotalMilliseconds);
                }
                times.Sort();
                if (times.Count > 0)
                {
                    lines.Add("switch_count: " + times.Count.ToString(CultureInfo.InvariantCulture));
                    lines.Add("switch_median_ms: " + F(times[times.Count / 2]));
                    lines.Add("switch_p95_ms: " + F(times[(int)Math.Min(times.Count - 1, Math.Ceiling(times.Count * 0.95) - 1)]));
                    lines.Add("switch_max_ms: " + F(times[times.Count - 1]));
                }
                proc.Refresh();
                lines.Add("after_switch_working_set_mb: " + F(proc.WorkingSet64 / 1048576.0));
                lines.Add("cpu_count: " + Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture));
                lines.Add("os: " + Environment.OSVersion.VersionString + (Environment.Is64BitProcess ? " x64" : " x86"));
                File.WriteAllLines(_file, lines, new UTF8Encoding(false));
                _log.Info("Perf: " + string.Join("; ", lines));
                return 0;
            }
            catch (Exception ex)
            {
                _log.Error("Perf run failed", ex);
                lines.Add("error: " + ex.GetType().Name + ": " + ex.Message);
                try { File.WriteAllLines(_file, lines, new UTF8Encoding(false)); } catch { /* nothing more to do */ }
                return 1;
            }
        }

        /// <summary>Returns once layout and rendering of everything queued so far are done.</summary>
        private static async Task Rendered()
            => await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);

        private static string F(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
    }
}
