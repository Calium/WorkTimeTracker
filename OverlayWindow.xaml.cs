using System;
using System.Windows;

namespace WorkTimeTracker
{
    public partial class OverlayWindow : Window
    {
        public OverlayWindow()
        {
            InitializeComponent();

            Loaded += OnLoaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            // Position in top-right corner
            var workingArea = SystemParameters.WorkArea;

            Left = workingArea.Right - Width - 10;
            Top = workingArea.Top + 10;
        }

        public void UpdateStatus(bool isIdle, string appId, string windowTitle)
        {
            Dispatcher.Invoke(() =>
            {
                StatusText.Text = isIdle ? "Status: Idle" : "Status: Tracking";
                AppText.Text = $"App: {appId}";
                WindowText.Text = $"Window: {windowTitle}";
            });
        }
    }
}
