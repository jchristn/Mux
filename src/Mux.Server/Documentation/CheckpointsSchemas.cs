namespace Mux.Server.Documentation
{
    using System.Collections.Generic;
    using static Mux.Server.Documentation.OpenApiBuilders;
    using M = WatsonWebserver.Core.OpenApi.OpenApiSchemaMetadata;

    /// <summary>
    /// Registers the reusable component schemas (with example values) used by the <c>Checkpoints</c> operations.
    /// </summary>
    internal static class CheckpointsSchemas
    {
        /// <summary>
        /// Adds this registrar's schemas to <paramref name="s"/>, keyed by component name.
        /// </summary>
        /// <param name="s">The <c>components.schemas</c> dictionary being built.</param>
        internal static void Register(Dictionary<string, M> s)
        {
            s["CheckpointStatus"] = Obj(new Dictionary<string, M>
            {
                ["WorkingDirectory"] = Pstr("The working directory queried."),
                ["IsRepository"] = Pbool("Whether the directory is a git repository."),
                ["CanUndo"] = Pbool("Whether a turn's changes can be undone."),
                ["CanRedo"] = Pbool("Whether an undone turn can be redone.")
            }, new Dictionary<string, object?> { ["WorkingDirectory"] = "C:/Code/Mux", ["IsRepository"] = true, ["CanUndo"] = true, ["CanRedo"] = false });

            s["CheckpointActionRequest"] = Obj(new Dictionary<string, M>
            {
                ["WorkingDirectory"] = Pstr("The working directory whose checkpoints to act on.")
            }, new Dictionary<string, object?> { ["WorkingDirectory"] = "C:/Code/Mux" }, new List<string> { "WorkingDirectory" }, "A request to undo or redo the last turn's file changes.");

            s["CheckpointActionResult"] = Obj(new Dictionary<string, M>
            {
                ["Restored"] = Pbool("Whether a checkpoint was restored (false when nothing to undo/redo)."),
                ["Label"] = PstrNullable("The label of the restored checkpoint, or null."),
                ["CanUndo"] = Pbool("Whether a further undo is available."),
                ["CanRedo"] = Pbool("Whether a redo is available.")
            }, new Dictionary<string, object?> { ["Restored"] = true, ["Label"] = "turn 3", ["CanUndo"] = false, ["CanRedo"] = true });
        }
    }
}
