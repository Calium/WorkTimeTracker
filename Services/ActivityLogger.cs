using System;
using WorkTimeTracker.Models;

namespace WorkTimeTracker.Services
{
    public class ActivityLogger
    {
        private readonly ActivityStore _store;

        private ActivitySegment? _currentSegment;

        public event Action<ActivitySegment>? SegmentClosed;

        public ActivityLogger(ActivityStore store)
        {
            _store = store;
        }

        public void HandleStateChanged(bool isIdle, string appId, string windowTitle)
        {
            // If idle, close any open segment and do not open a new one
            if (isIdle)
            {
                CloseCurrentSegment();
                return;
            }

            if (string.IsNullOrWhiteSpace(appId) && string.IsNullOrWhiteSpace(windowTitle))
            {
                // No active window, treat as idle for logging purposes
                CloseCurrentSegment();
                return;
            }

            // If there is an active segment with the same app/window, do nothing
            if (_currentSegment != null &&
                string.Equals(_currentSegment.AppId, appId, StringComparison.Ordinal) &&
                string.Equals(_currentSegment.WindowTitle, windowTitle, StringComparison.Ordinal))
            {
                return;
            }

            // App/window changed or we came back from idle -> close old and open new
            CloseCurrentSegment();

            _currentSegment = new ActivitySegment
            {
                AppId = appId,
                WindowTitle = windowTitle,
                Start = DateTime.Now
            };
        }

        public void Shutdown()
        {
            CloseCurrentSegment();
        }

        private void CloseCurrentSegment()
        {
            if (_currentSegment == null)
            {
                return;
            }

            _currentSegment.End = DateTime.Now;
            _store.AppendSegment(_currentSegment);

            SegmentClosed?.Invoke(_currentSegment);

            _currentSegment = null;
        }
    }
}