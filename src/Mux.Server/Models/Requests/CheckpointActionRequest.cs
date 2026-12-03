namespace Mux.Server.Models
{
    /// <summary>
    /// A request to undo or redo the last turn's file changes in a working directory.
    /// </summary>
    public class CheckpointActionRequest
    {
        /// <summary>The working directory whose checkpoints to act on.</summary>
        public string WorkingDirectory { get; set; } = string.Empty;
    }
}
