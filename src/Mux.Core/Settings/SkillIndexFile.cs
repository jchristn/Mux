namespace Mux.Core.Settings
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;
    using Mux.Core.Models;

    /// <summary>
    /// The <c>skills.json</c> document: <c>{ "skills": [ ... ] }</c>.
    /// </summary>
    internal sealed class SkillIndexFile
    {
        /// <summary>
        /// The per-skill index entries; null when the file has none.
        /// </summary>
        [JsonPropertyName("skills")]
        public List<SkillIndexEntry>? Skills { get; set; }
    }
}
