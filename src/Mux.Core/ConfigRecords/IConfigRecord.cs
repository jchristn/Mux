namespace Mux.Core.ConfigRecords
{
    /// <summary>
    /// A record in a configuration file that has a stable id (an MCP server, a prompt profile, a subagent, a hook, a
    /// custom command, a search provider). The id is a PrettyId minted by the record's store; it survives renames, so
    /// a REST route, the sync engine, or a change event can name the record without relying on its name.
    /// </summary>
    public interface IConfigRecord
    {
        /// <summary>
        /// The record's id, or null until the store assigns one. Never changed once assigned.
        /// </summary>
        string? Id { get; set; }

        /// <summary>
        /// The record's display name. Used to keep an id across a whole-list save that lost it, and, for record types
        /// whose names must be unique, to refuse a clash. Never null.
        /// </summary>
        string Name { get; }
    }
}
