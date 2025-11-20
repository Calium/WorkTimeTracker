using System;
using WorkTimeTracker.Models;
using WorkTimeTracker.Services;

namespace WorkTimeTracker
{
    /// <summary>
    /// Receives activity state changes and turns them into time segments.
    /// Applies a minimum segment duration filter before persisting.
    /// </summary>
    public class ActivityLogger
    {
        private readonly ActivityStore _store;
        private readonly TimeSpan _minSegmentDuration;

        private readonly object _lock = new object();

        private ActivitySegment? _currentSegment;
        private bool _isIdle;

        public event Action<ActivitySegment>? SegmentClosed;

        public ActivityLogger(ActivityStore store, TimeSpan minSegmentDuration)
        {
            _store = store;
            _minSegmentDuration = minSegmentDuration;
        }

        /// <summary>
        /// Called from ActivityMonitor whenever idle state or active app/window changes.
        /// Thread-safe.
        /// </summary>
        public void HandleStateChanged(bool isIdle, string appId, string windowTitle)
        {
            lock (_lock)
            {
                if (isIdle)
                {
                    // We just became idle or are staying idle
                    if (!_isIdle)
                    {
                        // Transition: active -> idle, close current segment
                        CloseCurrentSegment();
                    }

                    _isIdle = true;
                    return;
                }

                // Active state
                _isIdle = false;

                if (string.IsNullOrWhiteSpace(appId))
                {
                    // Unknown / invalid foreground window, close any active segment
                    CloseCurrentSegment();
                    return;
                }

                // If there is no current segment, start a new one
                if (_currentSegment == null)
                {
                    _currentSegment = new ActivitySegment
                    {
                        AppId = appId,
                        WindowTitle = windowTitle,
                        Start = DateTime.Now,
                        End = DateTime.Now
                    };

                    return;
                }

                // If app/window hasn't changed, just update end time
                if (string.Equals(_currentSegment.AppId, appId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(_currentSegment.WindowTitle, windowTitle, StringComparison.Ordinal))
                {
                    _currentSegment.End = DateTime.Now;
                    return;
                }

                // Foreground window changed -> close previous segment and start a new one
                CloseCurrentSegment();

                _currentSegment = new ActivitySegment
                {
                    AppId = appId,
                    WindowTitle = windowTitle,
                    Start = DateTime.Now,
                    End = DateTime.Now
                };
            }
        }

        /// <summary>
        /// Call when shutting down tracking so the last segment is flushed.
        /// </summary>
        public void Shutdown()
        {
            lock (_lock)
            {
                CloseCurrentSegment();
            }
        }

        private void CloseCurrentSegment()
        {
            if (_currentSegment == null)
            {
                return;
            }

            _currentSegment.End = DateTime.Now;

            var duration = _currentSegment.Duration;

            // Filter out too-short segments (noise)
            if (duration >= _minSegmentDuration)
            {
                try
                {
                    _store.AppendSegment(_currentSegment);
                }
                catch
                {
                    // Swallow storage errors – we don't want to crash the tracker
                }

                SegmentClosed?.Invoke(_currentSegment);
            }

            _currentSegment = null;
        }
    }
}