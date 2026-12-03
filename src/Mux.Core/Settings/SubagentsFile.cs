namespace Mux.Core.Settings
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;
    using Mux.Core.Subagents;

    /// <summary>
    /// The <c>subagents.json</c> document: <c>{ "subagents": [ ... ] }</c>.
    /// </summary>
    internal sealed class SubagentsFile
    {
        /// <summary>
        /// The subagent definitions; null when the file has none.
        /// </summary>
        [JsonPropertyName("subagents")]
        public List<SubagentDefinition>? Subagents { get; set; }
    }
}
