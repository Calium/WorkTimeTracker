namespace WorkTimeTracker.Models
{
    public class ProjectMapping
    {
        public long Id { get; set; }

        public string ProjectName { get; set; } = string.Empty;

        public string AppPattern { get; set; } = string.Empty;

        public string WindowPattern { get; set; } = string.Empty;
    }
}