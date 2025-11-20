using System;
using System.Timers;
using WorkTimeTracker.Interop;

namespace WorkTimeTracker.Services
{
    public class ActivityStateChangedEventArgs : EventArgs
    {
        public bool IsIdle { get; }

        public string AppId { get; }

        public string WindowTitle { get; }

        public ActivityStateChangedEventArgs(bool isIdle, string appId, string windowTitle)
        {
            IsIdle = isIdle;
            AppId = appId;
            WindowTitle = windowTitle;
        }
    }

    public class ActivityMonitor : IDisposable
    {
        private readonly System.Timers.Timer _timer;
        private readonly TimeSpan _idleThreshold;

        private DateTime _lastInputTime;
        private bool _isIdle;
        private string _currentAppId = string.Empty;
        private string _currentWindowTitle = string.Empty;

        public event EventHandler<ActivityStateChangedEventArgs>? ActivityStateChanged;

        public ActivityMonitor(TimeSpan idleThreshold, double pollIntervalMilliseconds = 1000)
        {
            _idleThreshold = idleThreshold;
            _lastInputTime = DateTime.Now;

            _timer = new System.Timers.Timer(pollIntervalMilliseconds);
            _timer.Elapsed += OnTimerElapsed;
            _timer.AutoReset = true;

            NativeMethods.GlobalInput += OnGlobalInput;
        }

        public void Start()
        {
            NativeMethods.InstallGlobalHooks();
            _timer.Start();
        }

        public void Stop()
        {
            _timer.Stop();
            NativeMethods.UninstallGlobalHooks();
        }

        private void OnGlobalInput()
        {
            _lastInputTime = DateTime.Now;
        }

        private void OnTimerElapsed(object? sender, ElapsedEventArgs e)
        {
            var now = DateTime.Now;
            var idleNow = now - _lastInputTime > _idleThreshold;

            var (appId, windowTitle) = NativeMethods.GetActiveWindowInfo();

            var appChanged = !string.Equals(appId, _currentAppId, StringComparison.Ordinal) ||
                             !string.Equals(windowTitle, _currentWindowTitle, StringComparison.Ordinal);

            var idleChanged = idleNow != _isIdle;

            if (appChanged || idleChanged)
            {
                _currentAppId = appId;
                _currentWindowTitle = windowTitle;
                _isIdle = idleNow;

                ActivityStateChanged?.Invoke(this,
                    new ActivityStateChangedEventArgs(_isIdle, _currentAppId, _currentWindowTitle));
            }
        }

        public void Dispose()
        {
            Stop();
            _timer.Dispose();
            NativeMethods.GlobalInput -= OnGlobalInput;
        }
    }
}