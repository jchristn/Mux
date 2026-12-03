namespace Mux.Server.Models
{
    /// <summary>
    /// The undo/redo availability for a working directory, from <c>GET /v3.0/api/checkpoints</c>.
    /// </summary>
    public class CheckpointStatus
    {
        /// <summary>The working directory queried.</summary>
        public string WorkingDirectory { get; set; } = string.Empty;

        /// <summary>Whether the directory is a git repository (checkpoints are only available in one).</summary>
        public bool IsRepository { get; set; }

        /// <summary>Whether a turn's changes can be undone.</summary>
        public bool CanUndo { get; set; }

        /// <summary>Whether an undone turn can be redone.</summary>
        public bool CanRedo { get; set; }
    }
}
