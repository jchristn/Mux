namespace Mux.Server.Models
{
    /// <summary>
    /// The result of an undo or redo: whether the working tree was restored and the new availability.
    /// </summary>
    public class CheckpointActionResult
    {
        /// <summary>Whether a checkpoint was restored (false when there was nothing to undo/redo).</summary>
        public bool Restored { get; set; }

        /// <summary>The label of the restored checkpoint, or null.</summary>
        public string? Label { get; set; }

        /// <summary>Whether a further undo is available.</summary>
        public bool CanUndo { get; set; }

        /// <summary>Whether a redo is available.</summary>
        public bool CanRedo { get; set; }
    }
}
