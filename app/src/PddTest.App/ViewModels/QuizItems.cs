using CommunityToolkit.Mvvm.ComponentModel;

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
}
