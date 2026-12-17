using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using PddTest.Core.Media;

namespace PddTest.App.Services
{
    /// <summary>Media import with Kazakh messages; shared by the question screen and the media library.</summary>
    public sealed class MediaActions
    {
        private readonly AppState _state;
        private readonly DialogService _dialogs;

        public MediaActions(AppState state, DialogService dialogs)
        {
            _state = state;
            _dialogs = dialogs;
        }

        public static string FileFilter =>
            Loc.Get("S.Media.FilterAll") + "|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp;*.mp4;*.m4v;*.wmv;*.avi|" +
            Loc.Get("S.Media.FilterImages") + "|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp|" +
            Loc.Get("S.Media.FilterVideos") + "|*.mp4;*.m4v;*.wmv;*.avi";

        /// <summary>Imports files and links them to a question (or only to the library when questionId is null).</summary>
        public async Task<int> ImportAndLink(IEnumerable<string> files, string? questionId)
        {
            var list = files.Where(f => !Directory.Exists(f)).ToList();
            if (list.Count == 0) return 0;
            long max = _state.MaxMediaBytes;
            var results = await Task.Run(() =>
            {
                var res = new List<MediaImportResult>();
                foreach (var f in list)
                {
                    var r = _state.Media.Import(f, max);
                    if (r.Item != null && questionId != null) _state.Media.Link(questionId, r.Item.Id);
                    res.Add(r);
                }
                _state.Media.WriteIndex();
                return res;
            });
            _state.RefreshMediaSet();

            var failed = results.Where(r => r.Item == null).ToList();
            if (failed.Count > 0) _dialogs.Warning(Loc.Get("S.Media.ImportProblems"), Describe(failed));
            return results.Count(r => r.Item != null);
        }

        public static string Describe(IEnumerable<MediaImportResult> failed)
        {
            var sb = new StringBuilder();
            bool videoHint = false;
            foreach (var r in failed.Take(12))
            {
                sb.Append("• ").Append(r.SourceName).Append(" — ").AppendLine(Reason(r.Status));
                if (r.Status == MediaImportStatus.UnsupportedVideo) videoHint = true;
            }
            if (failed.Count() > 12) sb.AppendLine("…");
            if (videoHint) sb.AppendLine().Append(Loc.Get("S.Media.ConvertHint"));
            return sb.ToString().TrimEnd();
        }

        public static string Reason(MediaImportStatus s) => s switch
        {
            MediaImportStatus.NotFound => Loc.Get("S.Media.Err.NotFound"),
            MediaImportStatus.TooLarge => Loc.Get("S.Media.Err.TooLarge"),
            MediaImportStatus.UnsupportedFormat => Loc.Get("S.Media.Err.Format"),
            MediaImportStatus.UnsupportedVideo => Loc.Get("S.Media.Err.Video"),
            MediaImportStatus.WebpUnavailable => Loc.Get("S.Media.Err.Webp"),
            MediaImportStatus.BadContent => Loc.Get("S.Media.Err.Content"),
            _ => Loc.Get("S.Media.Err.Other"),
        };
    }
}
