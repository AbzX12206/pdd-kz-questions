using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PddTest.App.Services;
using PddTest.Core.Rules;
using PddTest.Core.Sessions;
using PddTest.Core.Signs;

namespace PddTest.App.ViewModels
{
    /// <summary>A piece of a paragraph: plain text, a search hit or the current hit.</summary>
    public sealed class TextSegment
    {
        public TextSegment(string text, int mark)
        {
            Text = text;
            Mark = mark;
        }

        public string Text { get; }

        /// <summary>0 plain, 1 search hit, 2 current search hit.</summary>
        public int Mark { get; }
    }

    public sealed partial class PddBlockViewModel : ObservableObject
    {
        public PddBlockViewModel(PddBlock block)
        {
            Block = block;
            _segments = new[] { new TextSegment(block.Text, 0) };
        }

        public PddBlock Block { get; }
        public int Index => Block.Index;
        public string Text => Block.Text;
        public bool IsPart => Block.Kind == PddBlockKind.Part;
        public bool IsChapter => Block.Kind == PddBlockKind.Chapter || Block.Kind == PddBlockKind.Heading;
        public bool IsNote => Block.Kind == PddBlockKind.Note;
        public bool IsParagraph => Block.Kind == PddBlockKind.Paragraph;

        [ObservableProperty] private IReadOnlyList<TextSegment> _segments;
        [ObservableProperty] private bool _isTarget;
        [ObservableProperty] private bool _isBookmarked;
    }

    public sealed class PddTocItem
    {
        public PddTocItem(PddTocEntry entry) => Entry = entry;
        public PddTocEntry Entry { get; }
        public string Title => Entry.Title;
        public bool IsPart => Entry.Level == 0;
        public int BlockIndex => Entry.BlockIndex;
    }

    public sealed class PddBookmarkItem
    {
        public PddBookmarkItem(int block, string title, string snippet)
        {
            Block = block;
            Title = title;
            Snippet = snippet;
        }

        public int Block { get; }
        public string Title { get; }
        public string Snippet { get; }
        public string AutomationName => Title + ": " + Snippet;
    }

    /// <summary>Saved between runs (progress.db, key "pdd_reader"): bookmarks and where reading stopped.</summary>
    public sealed class PddReaderState
    {
        public int LastBlock { get; set; }
        public List<int> Bookmarks { get; set; } = new List<int>();
        /// <summary>Line count of the text the numbers belong to; a different text resets them.</summary>
        public int TextBlocks { get; set; }
    }

    /// <summary>«ПДД мәтіні»: the official text with contents, search, go to a point, bookmarks and links.</summary>
    public sealed partial class PddTextViewModel : PageViewModel
    {
        private const string StateKey = "pdd_reader";
        private readonly AppState _state;
        private readonly MainViewModel _main;
        private PddDocument _doc = PddDocument.Empty;
        private PddReaderState _saved = new PddReaderState();
        private IReadOnlyList<PddSearchHit> _hits = Array.Empty<PddSearchHit>();
        private string? _pendingRef;
        private int? _pendingBlock;
        private Func<Task>? _back;
        private int _top;
        private string? _relatedKey;

        [ObservableProperty] private string _searchText = "";
        [ObservableProperty] private string _hitText = "";
        [ObservableProperty] private bool _hasHits;
        [ObservableProperty] private string _goToText = "";
        [ObservableProperty] private string _message = "";
        [ObservableProperty] private bool _showToc = true;
        [ObservableProperty] private PddTocItem? _currentChapter;
        [ObservableProperty] private string _contextTitle = "";
        [ObservableProperty] private int _relatedCount;
        [ObservableProperty] private string _relatedText = "";
        [ObservableProperty] private bool _currentBookmarked;
        [ObservableProperty] private bool _canGoBack;
        [ObservableProperty] private List<SignRecord> _contextSigns = new List<SignRecord>();

        public PddTextViewModel(AppState state, MainViewModel main)
        {
            _state = state;
            _main = main;
        }

        public override Section Section => Embedded ? Section.Editor : Section.PddText;

        public ObservableCollection<PddBlockViewModel> Blocks { get; } = new ObservableCollection<PddBlockViewModel>();
        public ObservableCollection<PddTocItem> Toc { get; } = new ObservableCollection<PddTocItem>();
        public ObservableCollection<PddBookmarkItem> Bookmarks { get; } = new ObservableCollection<PddBookmarkItem>();

        /// <summary>Shown inside a dialog (question editor): no links that leave the dialog.</summary>
        public bool Embedded { get; set; }

        public bool ShowLinks => !Embedded;

        /// <summary>The block at the top of the text when the screen was last scrolled.</summary>
        public int TopBlock => _top;

        public bool HasText => Blocks.Count > 0;

        public bool HasBookmarks => Bookmarks.Count > 0;
        public bool HasMessage => Message.Length > 0;
        public bool HasContextSigns => ContextSigns.Count > 0;

        partial void OnMessageChanged(string value) => OnPropertyChanged(nameof(HasMessage));
        partial void OnContextSignsChanged(List<SignRecord> value) => OnPropertyChanged(nameof(HasContextSigns));

        /// <summary>The view scrolls so that this block is at the top.</summary>
        public event Action<int>? ScrollRequested;

        /// <summary>Open at a question's or sign's rule_ref; <paramref name="back"/> returns to where it was opened from.</summary>
        public void OpenRef(string? ruleRef, Func<Task>? back = null)
        {
            _pendingRef = ruleRef ?? "";
            _back = back;
        }

        /// <summary>Screenshot runs: open with a search.</summary>
        internal void OpenSearch(string text) => _pendingSearch = text;

        private string? _pendingSearch;

        public override async Task OnNavigatedTo()
        {
            CanGoBack = _back != null;
            _doc = await Task.Run(() => _state.PddDocument);
            if (Blocks.Count == 0)
            {
                foreach (var b in _doc.Blocks) Blocks.Add(new PddBlockViewModel(b));
                foreach (var t in _doc.Toc) Toc.Add(new PddTocItem(t));
                OnPropertyChanged(nameof(HasText));
            }
            if (Blocks.Count == 0)
            {
                Message = Loc.Get("S.Pdd.NoText");
                _pendingRef = null;
                return;
            }
            LoadSaved();

            bool noTarget = false;
            if (_pendingRef != null)
            {
                var r = _doc.Resolve(_pendingRef);
                if (r.Found)
                {
                    Message = r.Match == RefMatch.Parent
                        ? Loc.Format("S.Pdd.ParentOnly", string.Join("; ", r.Missing), PddDocument.Label(r.Key!))
                        : "";
                    _pendingBlock = r.Block;
                }
                else
                {
                    // Not in the text: say so and show the contents instead of failing.
                    Message = string.IsNullOrWhiteSpace(_pendingRef) ? Loc.Get("S.Pdd.NoRef") : Loc.Format("S.Pdd.RefNotFound", _pendingRef);
                    ShowToc = true;
                    _pendingBlock = 0;
                    noTarget = true;
                }
                _pendingRef = null;
            }
            int target = _pendingBlock ?? Math.Max(0, Math.Min(_saved.LastBlock, Blocks.Count - 1));
            MarkTarget(noTarget ? null : _pendingBlock);
            _pendingBlock = null;
            if (_pendingSearch != null)
            {
                SearchText = _pendingSearch;
                _pendingSearch = null;
                RunSearch();
                if (_hits.Count > 0) target = _hits[0].Block;
            }
            ScrollTo(target);
        }

        public override void OnNavigatedFrom() => Save();

        private void LoadSaved()
        {
            try
            {
                _saved = _state.Store.GetJson<PddReaderState>(StateKey) ?? new PddReaderState();
            }
            catch (Exception ex)
            {
                _state.Log.Error("Could not read the reading position", ex);
                _saved = new PddReaderState();
            }
            if (_saved.TextBlocks != Blocks.Count) _saved = new PddReaderState { TextBlocks = Blocks.Count };
            _saved.Bookmarks = _saved.Bookmarks.Where(b => b >= 0 && b < Blocks.Count).Distinct().OrderBy(b => b).ToList();
            RefreshBookmarks();
        }

        private void Save()
        {
            try
            {
                _saved.LastBlock = _top;
                _saved.TextBlocks = Blocks.Count;
                _state.Store.SetJson(StateKey, _saved);
            }
            catch (Exception ex)
            {
                _state.Log.Error("Could not save the reading position", ex);
            }
        }

        private void RefreshBookmarks()
        {
            Bookmarks.Clear();
            foreach (var b in _saved.Bookmarks)
            {
                var key = _doc.PointOf(b);
                var title = key != null ? PddDocument.Label(key) : _doc.ChapterOf(b)?.Title ?? "";
                // The snippet starts with the point's own number («10. …»): the title already says it.
                var snippet = System.Text.RegularExpressions.Regex.Replace(_doc.Snippet(b), @"^\d+(?:[.\-]\d+)*[.)]\s*", "");
                Bookmarks.Add(new PddBookmarkItem(b, title, snippet));
            }
            foreach (var v in Blocks) v.IsBookmarked = _saved.Bookmarks.Contains(v.Index);
            OnPropertyChanged(nameof(HasBookmarks));
            CurrentBookmarked = _saved.Bookmarks.Contains(BookmarkBlock(_top));
        }

        private void MarkTarget(int? block)
        {
            foreach (var b in Blocks.Where(x => x.IsTarget)) b.IsTarget = false;
            if (block is int i && i >= 0 && i < Blocks.Count) Blocks[i].IsTarget = true;
        }

        private void ScrollTo(int block)
        {
            block = Math.Max(0, Math.Min(block, Blocks.Count - 1));
            SetTop(block);
            ScrollRequested?.Invoke(block);
        }

        /// <summary>The view reports the first visible block while scrolling.</summary>
        public void SetTop(int block)
        {
            if (block < 0 || block >= Blocks.Count) return;
            _top = block;
            var chapter = _doc.ChapterOf(block);
            CurrentChapter = chapter == null ? null : Toc.FirstOrDefault(t => t.Entry == chapter);
            var key = _doc.PointOf(block);
            ContextTitle = key != null ? PddDocument.Label(key) : chapter?.Title ?? "";
            if (key != _relatedKey || _relatedKey == null)
            {
                // Scrolling inside one point does not count the questions again.
                _relatedKey = key;
                RelatedCount = key == null ? 0 : _state.Bank.OkQuestions.Count(q => PddDocument.RefersTo(q.RuleRef, key));
                RelatedText = Loc.Format("S.Pdd.Related", RelatedCount);
            }
            var codes = new List<SignRecord>();
            int pointStart = key != null && _doc.Anchors.TryGetValue(key, out var ps) ? ps : block;
            for (int i = Math.Max(pointStart, block - 3); i <= Math.Min(Blocks.Count - 1, block + 3); i++)
                foreach (var r in _doc.CodesIn(i, _state.Signs))
                    if (!codes.Contains(r)) codes.Add(r);
            ContextSigns = codes.Take(12).ToList();
            CurrentBookmarked = _saved.Bookmarks.Contains(BookmarkBlock(block));
        }

        /// <summary>A bookmark is put on the point the top block belongs to (or the block itself outside points).</summary>
        private int BookmarkBlock(int block)
        {
            var key = _doc.PointOf(block);
            return key != null && _doc.Anchors.TryGetValue(key, out var b) ? b : block;
        }

        // ---------- contents ----------

        [RelayCommand]
        private void OpenChapter(PddTocItem? item)
        {
            if (item == null) return;
            Message = "";
            MarkTarget(null);
            ScrollTo(item.BlockIndex);
        }

        [RelayCommand]
        private void ToggleToc() => ShowToc = !ShowToc;

        // ---------- search ----------

        partial void OnSearchTextChanged(string value) => RunSearch();

        private int _hit = -1;

        private void RunSearch()
        {
            foreach (var b in Blocks.Where(x => x.Segments.Count > 1 || x.Segments[0].Mark != 0))
                b.Segments = new[] { new TextSegment(b.Text, 0) };
            _hits = _doc.Search(SearchText);
            HasHits = _hits.Count > 0;
            _hit = -1;
            if (SearchText.Trim().Length < 2) { HitText = ""; return; }
            if (_hits.Count == 0) { HitText = Loc.Get("S.Pdd.NoHits"); return; }
            foreach (var g in _hits.GroupBy(h => h.Block)) Paint(g.Key, -1);
            // First hit at or after the current position.
            int from = _hits.Select((h, i) => (h, i)).FirstOrDefault(x => x.h.Block >= _top).i;
            Show(from);
        }

        private void Paint(int block, int current)
        {
            var text = Blocks[block].Text;
            var segs = new List<TextSegment>();
            int pos = 0;
            for (int i = 0; i < _hits.Count; i++)
            {
                var h = _hits[i];
                if (h.Block != block) continue;
                if (h.Start > pos) segs.Add(new TextSegment(text.Substring(pos, h.Start - pos), 0));
                segs.Add(new TextSegment(text.Substring(h.Start, h.Length), i == current ? 2 : 1));
                pos = h.Start + h.Length;
            }
            if (pos < text.Length) segs.Add(new TextSegment(text.Substring(pos), 0));
            Blocks[block].Segments = segs;
        }

        private void Show(int i)
        {
            if (_hits.Count == 0) return;
            i = (i % _hits.Count + _hits.Count) % _hits.Count;
            int old = _hit;
            _hit = i;
            if (old >= 0 && old < _hits.Count) Paint(_hits[old].Block, _hit);
            Paint(_hits[i].Block, _hit);
            HitText = Loc.Format("S.Pdd.HitCount", i + 1, _hits.Count);
            ScrollTo(Math.Max(0, _hits[i].Block - 1));
        }

        [RelayCommand]
        private void NextHit() => Show(_hit + 1);

        [RelayCommand]
        private void PreviousHit() => Show(_hit - 1);

        [RelayCommand]
        private void ClearSearch() => SearchText = "";

        // ---------- go to a point ----------

        [RelayCommand]
        private void GoTo()
        {
            var input = (GoToText ?? "").Trim();
            if (input.Length == 0) return;
            int b = _doc.GoTo(input);
            if (b < 0)
            {
                Message = Loc.Format("S.Pdd.GoToNotFound", input);
                ShowToc = true;
                return;
            }
            Message = "";
            MarkTarget(b);
            ScrollTo(b);
        }

        [RelayCommand]
        private void CloseMessage() => Message = "";

        // ---------- bookmarks ----------

        [RelayCommand]
        private void ToggleBookmark()
        {
            int b = BookmarkBlock(_top);
            if (!_saved.Bookmarks.Remove(b))
            {
                _saved.Bookmarks.Add(b);
                _saved.Bookmarks.Sort();
                _main.ShowToast(Loc.Get("S.Pdd.Bookmarked"));
            }
            Save();
            RefreshBookmarks();
        }

        [RelayCommand]
        private void OpenBookmark(PddBookmarkItem? item)
        {
            if (item == null) return;
            Message = "";
            MarkTarget(item.Block);
            ScrollTo(item.Block);
        }

        [RelayCommand]
        private void RemoveBookmark(PddBookmarkItem? item)
        {
            if (item == null) return;
            _saved.Bookmarks.Remove(item.Block);
            Save();
            RefreshBookmarks();
        }

        // ---------- links ----------

        [RelayCommand]
        private async Task OpenRelated()
        {
            var key = _doc.PointOf(_top);
            if (key == null) return;
            var list = _state.Bank.OkQuestions.Where(q => PddDocument.RefersTo(q.RuleRef, key)).ToList();
            if (list.Count == 0) return;
            Save();
            await _main.StartQuiz(_state.Study.CreateFromQuestions(QuizMode.Search, list, 0));
        }

        [RelayCommand]
        private Task OpenSign(SignRecord? sign)
        {
            if (sign == null) return Task.CompletedTask;
            Save();
            return _main.Navigate<SignsViewModel>(vm => vm.SelectKey = sign.Key);
        }

        [RelayCommand]
        private Task Back() => _back != null ? _back() : _main.NavigateSection(Section.Home);

        public override bool HandleKey(Key key, ModifierKeys modifiers)
        {
            if (key == Key.F3)
            {
                if (modifiers == ModifierKeys.Shift) PreviousHit(); else NextHit();
                return true;
            }
            if (modifiers == ModifierKeys.Control && key == Key.D)
            {
                ToggleBookmark();
                return true;
            }
            return false;
        }
    }
}
