using System;

namespace WorkTimeTracker.Models
{
    public class ActivitySegment
    {
        public string AppId { get; set; } = string.Empty;

        public string WindowTitle { get; set; } = string.Empty;

        public DateTime Start { get; set; }

        public DateTime End { get; set; }

        public TimeSpan Duration => End - Start;
    }
}
