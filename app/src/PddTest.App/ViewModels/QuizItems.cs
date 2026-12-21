using CommunityToolkit.Mvvm.ComponentModel;
using PddTest.App.Services;

namespace PddTest.App.ViewModels
{
    public enum OptionState
    {
        Normal,
        Selected,
        Correct,
        Wrong,
        Missed,
    }

    public sealed partial class OptionViewModel : ObservableObject
    {
        [ObservableProperty] private OptionState _state;
        [ObservableProperty] private string _automationName = "";

        public OptionViewModel(int displayIndex, string text)
        {
            DisplayIndex = displayIndex;
            Text = text;
        }

        public int DisplayIndex { get; }
        public int Number => DisplayIndex + 1;
        public string Text { get; }
    }

    public sealed partial class NavCellViewModel : ObservableObject
    {
        [ObservableProperty] private bool _isAnswered;
        [ObservableProperty] private bool _isFlagged;
        [ObservableProperty] private bool _isCurrent;
        [ObservableProperty] private string _resultState = "None";
        [ObservableProperty] private string _automationName = "";

        public NavCellViewModel(int index)
        {
            Index = index;
        }

        public int Index { get; }
        public int Number => Index + 1;
    }

    public sealed partial class MediaViewModel : ObservableObject
    {
        [ObservableProperty] private string _caption = "";

        public MediaViewModel(long mediaId, string path, string thumbPath, bool isVideo, string caption)
        {
            MediaId = mediaId;
            Path = path;
            ThumbPath = thumbPath;
            IsVideo = isVideo;
            _caption = caption;
        }

        public long MediaId { get; }
        public string Path { get; }
        public string ThumbPath { get; }
        public bool IsVideo { get; }
        public bool IsImage => !IsVideo;
    }

    /// <summary>A sign picture shown with a question or in the sign reference.</summary>
    public sealed class SignPictureViewModel
    {
        public SignPictureViewModel(PddTest.Core.Signs.SignRecord record, System.Windows.Media.ImageSource image)
        {
            Record = record;
            Image = image;
        }

        public PddTest.Core.Signs.SignRecord Record { get; }
        public System.Windows.Media.ImageSource Image { get; }
        public string Code => Record.Code;
        public string Name => Record.Name;
        public string Caption => Record.Code + " «" + Record.Name + "»";

        /// <summary>Screen readers read the sign's code and name.</summary>
        public string AutomationName => Loc.Format(Record.Kind == PddTest.Core.Signs.SignKind.Sign ? "S.Signs.PictureName" : "S.Signs.MarkingPictureName", Record.Code, Record.Name);
    }

    /// <summary>One numbered picture of a question that compares pictures («1-сурет», «2-сурет»).</summary>
    public sealed class FigureViewModel
    {
        public FigureViewModel(string label, System.Windows.Media.ImageSource image, bool isSign)
        {
            Label = label;
            Image = image;
            IsSign = isSign;
        }

        public string Label { get; }
        public System.Windows.Media.ImageSource Image { get; }

        /// <summary>Sign and marking pictures get the light sign background (dark theme); scenes have their own.</summary>
        public bool IsSign { get; }

        public string AutomationName => Loc.Format("S.Quiz.FigureName", Label);
    }
}
