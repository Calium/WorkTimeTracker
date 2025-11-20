using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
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

        private bool _isClickThrough = true;

        public OverlayWindow()
        {
            InitializeComponent();

            Loaded += OnLoaded;
            SourceInitialized += OnSourceInitialized;

            MouseLeftButtonDown += OnMouseLeftButtonDown;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            // Position in top-right corner initially
            var workingArea = SystemParameters.WorkArea;

            Left = workingArea.Right - Width - 10;
            Top = workingArea.Top + 10;
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            ApplyClickThroughState();
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // Only allow dragging when NOT click-through
            if (!_isClickThrough && e.LeftButton == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                }
                catch
                {
                    // Ignore potential exceptions if window state changes mid-drag
                }
            }
        }

        /// <summary>
        /// Public API: set whether the overlay is click-through (passthrough) or interactive.
        /// </summary>
        public void SetClickThrough(bool clickThrough)
        {
            _isClickThrough = clickThrough;
            ApplyClickThroughState();
        }

        private void ApplyClickThroughState()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            var exStyle = GetWindowLong(hwnd, GwlExstyle);

            // Always keep TOOLWINDOW (no Alt+Tab)
            exStyle |= WsExToolwindow;

            if (_isClickThrough)
            {
                // Enable passthrough
                exStyle |= WsExTransparent;
            }
            else
            {
                // Disable passthrough so we can click/drag it
                exStyle &= ~WsExTransparent;
            }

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