using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace WorkTimeTracker
{
    public partial class OverlayWindow : Window
    {
        private const int GwlExstyle = -20;
        private const int WsExTransparent = 0x00000020;
        private const int WsExToolwindow = 0x00000080;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        public OverlayWindow()
        {
            InitializeComponent();

            Loaded += OnLoaded;
            SourceInitialized += OnSourceInitialized;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            // Position in top-right corner
            var workingArea = SystemParameters.WorkArea;

            Left = workingArea.Right - Width - 10;
            Top = workingArea.Top + 10;
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            MakeClickThrough();
        }

        private void MakeClickThrough()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            var exStyle = GetWindowLong(hwnd, GwlExstyle);

            // WS_EX_TRANSPARENT  -> mouse events pass through to underlying windows
            // WS_EX_TOOLWINDOW   -> don't show in Alt+Tab
            exStyle |= WsExTransparent | WsExToolwindow;

            SetWindowLong(hwnd, GwlExstyle, exStyle);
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