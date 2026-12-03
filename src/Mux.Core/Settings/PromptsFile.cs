namespace Mux.Core.Settings
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;
    using Mux.Core.Models;

    /// <summary>
    /// The <c>prompts.json</c> document: the switchable prompt profiles and the forward-tolerant <c>operational</c>
    /// override map (catalog key to override text). An absent key resolves to the coded default, so a missing or
    /// empty map is valid.
    /// </summary>
    internal sealed class PromptsFile
    {
        /// <summary>
        /// The prompt profiles; null when the file has none.
        /// </summary>
        [JsonPropertyName("prompts")]
        public List<PromptProfile>? Prompts { get; set; }

        /// <summary>
        /// The operational-prompt overrides. Null or empty means every operational prompt uses its coded default.
        /// </summary>
        [JsonPropertyName("operational")]
        public Dictionary<string, string>? Operational { get; set; }
    }
}
