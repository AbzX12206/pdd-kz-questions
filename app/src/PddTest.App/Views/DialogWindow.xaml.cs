using System.Windows;
using System.Windows.Media;

namespace PddTest.App.Views
{
    public enum DialogKind
    {
        Info,
        Question,
        Warning,
        Error,
    }

    public partial class DialogWindow : Window
    {
        public DialogWindow()
        {
            InitializeComponent();
        }

        public void Setup(DialogKind kind, string title, string message, object? body, string okText, string? cancelText, bool danger, string? details)
        {
            Title = title;
            TitleText.Text = title;
            MessageText.Text = message;
            MessageText.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
            Body.Content = body;
            BodyScroll.Visibility = body == null ? Visibility.Collapsed : Visibility.Visible;
            OkButton.Content = okText;
            if (danger) OkButton.Style = (Style)FindResource("Btn.Danger");
            if (cancelText == null) CancelButton.Visibility = Visibility.Collapsed;
            else CancelButton.Content = cancelText;
            if (!string.IsNullOrEmpty(details))
            {
                DetailsPanel.Visibility = Visibility.Visible;
                DetailsText.Text = details;
            }

            KindIcon.Data = (Geometry)FindResource(kind switch
            {
                DialogKind.Error => "Icon.Warning",
                DialogKind.Warning => "Icon.Warning",
                DialogKind.Question => "Icon.Help",
                _ => "Icon.Info",
            });
            KindIcon.Foreground = (Brush)FindResource(kind == DialogKind.Error ? "Brush.Danger" : kind == DialogKind.Warning ? "Brush.Flag" : "Brush.Accent");
            System.Windows.Automation.AutomationProperties.SetName(this, title);
        }

        private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
