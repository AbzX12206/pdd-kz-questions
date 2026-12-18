using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using PddTest.App.Services;

namespace PddTest.App.Controls
{
    /// <summary>
    /// Video player on Windows Media Foundation (MediaElement). Own controls: play/pause, replay, seek, volume,
    /// speed 0.5×/1×/1.5×. Never starts by itself. Space toggles the active player.
    /// </summary>
    public partial class VideoPlayer : UserControl
    {
        public static readonly DependencyProperty SourcePathProperty = DependencyProperty.Register(
            nameof(SourcePath), typeof(string), typeof(VideoPlayer), new PropertyMetadata(null, (d, e) => ((VideoPlayer)d).OnSourceChanged()));

        public static readonly DependencyProperty MediaIdProperty = DependencyProperty.Register(
            nameof(MediaId), typeof(long), typeof(VideoPlayer), new PropertyMetadata(0L));

        private readonly DispatcherTimer _timer;
        private bool _playing;
        private bool _seeking;
        private bool _updatingSeek;

        /// <summary>The player that Space controls (the last one loaded and visible).</summary>
        public static VideoPlayer? Active { get; private set; }

        /// <summary>Raised when the duration of a video becomes known (stored for the media library).</summary>
        public static event Action<long, long>? DurationKnown;

        public VideoPlayer()
        {
            InitializeComponent();
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += (_, __) => UpdatePosition();
            Loaded += (_, __) => Active = this;
            Unloaded += (_, __) =>
            {
                Stop();
                if (ReferenceEquals(Active, this)) Active = null;
            };
            Media.Volume = 0.5;
        }

        public string? SourcePath
        {
            get => (string?)GetValue(SourcePathProperty);
            set => SetValue(SourcePathProperty, value);
        }

        public long MediaId
        {
            get => (long)GetValue(MediaIdProperty);
            set => SetValue(MediaIdProperty, value);
        }

        private void OnSourceChanged()
        {
            Stop();
            ErrorPanel.Visibility = Visibility.Collapsed;
            Seek.Value = 0;
            TimeText.Text = "00:00 / 00:00";
            if (string.IsNullOrEmpty(SourcePath))
            {
                Media.Source = null;
                return;
            }
            Media.Source = new Uri(SourcePath, UriKind.Absolute);
            // Load the first frame without playing and without sound.
            Media.IsMuted = true;
            Media.Play();
            Media.Pause();
            Media.IsMuted = false;
            Active = this;
        }

        public void TogglePlay()
        {
            if (Media.Source == null || ErrorPanel.Visibility == Visibility.Visible) return;
            if (_playing)
            {
                Media.Pause();
                SetPlaying(false);
            }
            else
            {
                Media.Play();
                SetPlaying(true);
            }
        }

        private void Stop()
        {
            if (_playing) Media.Pause();
            SetPlaying(false);
        }

        private void SetPlaying(bool playing)
        {
            _playing = playing;
            PlayIcon.Data = (Geometry)FindResource(playing ? "Icon.Pause" : "Icon.Play");
            PlayIcon.Filled = !playing;
            System.Windows.Automation.AutomationProperties.SetName(PlayButton, Loc.Get(playing ? "S.Video.Pause" : "S.Video.Play"));
            if (playing) _timer.Start();
            else _timer.Stop();
            UpdatePosition();
        }

        private void OnPlayPause(object sender, RoutedEventArgs e) => TogglePlay();

        private void OnReplay(object sender, RoutedEventArgs e)
        {
            if (Media.Source == null) return;
            Media.Position = TimeSpan.Zero;
            Media.Play();
            SetPlaying(true);
        }

        private void OnOpened(object sender, RoutedEventArgs e)
        {
            if (Media.NaturalDuration.HasTimeSpan)
            {
                Seek.Maximum = Math.Max(0.1, Media.NaturalDuration.TimeSpan.TotalSeconds);
                if (MediaId != 0) DurationKnown?.Invoke(MediaId, (long)Media.NaturalDuration.TimeSpan.TotalMilliseconds);
            }
            UpdatePosition();
        }

        private void OnEnded(object sender, RoutedEventArgs e)
        {
            Media.Pause();
            SetPlaying(false);
        }

        private void OnFailed(object sender, ExceptionRoutedEventArgs e)
        {
            SetPlaying(false);
            ErrorPanel.Visibility = Visibility.Visible;
        }

        private void UpdatePosition()
        {
            if (_seeking) return;
            _updatingSeek = true;
            Seek.Value = Media.Position.TotalSeconds;
            _updatingSeek = false;
            var total = Media.NaturalDuration.HasTimeSpan ? Media.NaturalDuration.TimeSpan : TimeSpan.Zero;
            TimeText.Text = Loc.Duration(Media.Position) + " / " + Loc.Duration(total);
        }

        private void OnSeekStart(object sender, System.Windows.Input.MouseButtonEventArgs e) => _seeking = true;

        private void OnSeekEnd(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _seeking = false;
            Media.Position = TimeSpan.FromSeconds(Seek.Value);
            UpdatePosition();
        }

        private void OnSeek(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_updatingSeek || _seeking) return;
            Media.Position = TimeSpan.FromSeconds(e.NewValue); // keyboard arrows on the slider
        }

        private void OnVolume(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (Media != null) Media.Volume = e.NewValue;
        }

        private void OnSpeed(object sender, SelectionChangedEventArgs e)
        {
            if (Media == null || !(Speed.SelectedItem is ComboBoxItem item)) return;
            Media.SpeedRatio = double.Parse((string)item.Tag, CultureInfo.InvariantCulture);
        }
    }
}
