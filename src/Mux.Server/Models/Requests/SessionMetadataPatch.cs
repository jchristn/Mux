namespace Mux.Server.Models
{
    using System.Collections.Generic;

    /// <summary>
    /// Request body for <c>PATCH /v3.0/api/sessions/{id}/metadata</c>: incremental label/tag edits applied to
    /// an existing session. All fields are optional; each is applied in order (adds/sets before removals).
    /// </summary>
    public class SessionMetadataPatch
    {
        /// <summary>Labels to add (normalized; deduped case-insensitively).</summary>
        public List<string>? AddLabels { get; set; }

        /// <summary>Labels to remove.</summary>
        public List<string>? RemoveLabels { get; set; }

        /// <summary>Tags to set/upsert by key.</summary>
        public List<SessionTagDto>? SetTags { get; set; }

        /// <summary>Tag keys to remove.</summary>
        public List<string>? RemoveTagKeys { get; set; }
    }
}
