namespace Mux.Core.ConfigRecords
{
    using System.Collections.Generic;

    /// <summary>
    /// Thrown when a configuration record or keyed entry named by id (or key) does not exist. A REST route maps it to
    /// <c>404</c>.
    /// </summary>
    public class ConfigRecordNotFoundException : KeyNotFoundException
    {
        /// <summary>The record type, for example <c>MCP server</c>.</summary>
        public string RecordKind { get; }

        /// <summary>The id or key that was not found.</summary>
        public string Id { get; }

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="recordKind">The record type.</param>
        /// <param name="id">The id or key that was not found.</param>
        public ConfigRecordNotFoundException(string recordKind, string id)
            : base("No " + (recordKind ?? "record") + " has id '" + (id ?? string.Empty) + "'.")
        {
            RecordKind = recordKind ?? string.Empty;
            Id = id ?? string.Empty;
        }
    }
}
