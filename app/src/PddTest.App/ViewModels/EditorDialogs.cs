using System.Collections.Generic;
using System.Linq;
using PddTest.App.Services;
using PddTest.Core.Editing;
using PddTest.Core.Questions;

namespace PddTest.App.ViewModels
{
    /// <summary>One version of a question, shown read-only (conflict comparison, similar question).</summary>
    public sealed class ConflictSide
    {
        public ConflictSide(string label, QuestionDraft draft, AppState state)
        {
            Label = label;
            Topic = string.IsNullOrEmpty(draft.Topic) ? "" : state.TopicName(draft.Topic);
            Text = draft.Text;
            Options = draft.Options.Select((o, i) => new PreviewOption(i + 1, o, i == draft.Correct, state.Shuffler.IsPinned(o))).ToList();
            Explanation = draft.Explanation;
            Rule = string.IsNullOrWhiteSpace(draft.RuleRef) ? "" : Loc.Format("S.Conflict.Rule", RuleRefFormat.Display(draft.RuleRef));
            Correct = draft.Correct >= 0 && draft.Correct < draft.Options.Count ? Loc.Format("S.Conflict.Correct", draft.Correct + 1) : "";
        }

        public string Label { get; }
        public string Topic { get; }
        public string Text { get; }
        public IReadOnlyList<PreviewOption> Options { get; }
        public string Explanation { get; }
        public string Rule { get; }
        public string Correct { get; }
    }

    /// <summary>Side by side: the user's edit and the new version from the updated base.</summary>
    public sealed class ConflictCompareViewModel
    {
        public ConflictCompareViewModel(EditConflict c, AppState state)
        {
            Mine = new ConflictSide(Loc.Get("S.Conflict.Mine"), c.Edit.Draft, state);
            New = new ConflictSide(Loc.Get("S.Conflict.New"), QuestionDraft.From(c.NewBase), state);
        }

        public ConflictSide Mine { get; }
        public ConflictSide New { get; }
    }

    public static class EditorDialogs
    {
        /// <summary>
        /// Asks about each question whose source text changed under the user's edit: keep mine, take the new one, or later.
        /// "Кейінірек" stops asking; until a decision the edit stays in use. Returns the number resolved.
        /// </summary>
        public static int ResolveConflicts(AppState state, DialogService dialogs)
        {
            int resolved = 0;
            foreach (var c in state.Merged.Conflicts.ToList())
            {
                int choice = dialogs.Choose(Loc.Get("S.Conflict.Title"), Loc.Format("S.Conflict.Text", c.Id), new ConflictCompareViewModel(c, state),
                    Loc.Get("S.Conflict.Keep"), Loc.Get("S.Conflict.Take"), Loc.Get("S.Conflict.Later"), wide: true);
                if (choice < 0) break;
                state.Edits.ResolveConflict(c, keepMine: choice == 0);
                resolved++;
            }
            if (resolved > 0) state.RefreshEdits();
            return resolved;
        }
    }
}
