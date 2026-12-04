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
                ["workingDirectory"] = Pstr("The working directory queried."),
                ["isRepository"] = Pbool("Whether the directory is a git repository."),
                ["canUndo"] = Pbool("Whether a turn's changes can be undone."),
                ["canRedo"] = Pbool("Whether an undone turn can be redone.")
            }, new Dictionary<string, object?> { ["workingDirectory"] = "C:/Code/Mux", ["isRepository"] = true, ["canUndo"] = true, ["canRedo"] = false });

            s["CheckpointActionRequest"] = Obj(new Dictionary<string, M>
            {
                ["workingDirectory"] = Pstr("The working directory whose checkpoints to act on.")
            }, new Dictionary<string, object?> { ["workingDirectory"] = "C:/Code/Mux" }, new List<string> { "workingDirectory" }, "A request to undo or redo the last turn's file changes.");

            s["CheckpointActionResult"] = Obj(new Dictionary<string, M>
            {
                ["restored"] = Pbool("Whether a checkpoint was restored (false when nothing to undo/redo)."),
                ["label"] = PstrNullable("The label of the restored checkpoint, or null."),
                ["canUndo"] = Pbool("Whether a further undo is available."),
                ["canRedo"] = Pbool("Whether a redo is available.")
            }, new Dictionary<string, object?> { ["restored"] = true, ["label"] = "turn 3", ["canUndo"] = false, ["canRedo"] = true });
        }
    }
}
