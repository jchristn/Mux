namespace Mux.Server.Models
{
    /// <summary>
    /// A single task in a run's task-plan snapshot, projected for the run-state route.
    /// </summary>
    public class RunTaskDto
    {
        /// <summary>The task id.</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>The task title.</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>The task status: pending, in_progress, completed, failed, skipped, or blocked.</summary>
        public string Status { get; set; } = string.Empty;
    }
}
