namespace Mux.Server.Models
{
    /// <summary>
    /// A configuration record as the REST API sends it: every record carries its stable id and its revision.
    /// </summary>
    public interface IRecordDto
    {
        /// <summary>
        /// The stable record id (PrettyId), or null on a create body.
        /// </summary>
        string? Id { get; set; }

        /// <summary>
        /// The record's revision, sent back in <c>If-Match</c>; ignored on writes.
        /// </summary>
        string? Revision { get; set; }
    }
}
