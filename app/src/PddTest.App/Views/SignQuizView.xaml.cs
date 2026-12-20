using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PddTest.App.Views
{
    public partial class SignQuizView : UserControl
    {
        public SignQuizView()
        {
            InitializeComponent();
        }

        /// <summary>After an answer the feedback can be below the options at large text sizes: scroll it into view.</summary>
        private void OnFeedbackVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is true)
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Feedback.BringIntoView()));
        }
    }
}
