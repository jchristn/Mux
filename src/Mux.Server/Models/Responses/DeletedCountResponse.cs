namespace Mux.Server.Models
{
    using System.Text.Json.Serialization;

    /// <summary>
    /// Response of a delete-by-filter call: how many records were removed.
    /// </summary>
    public class DeletedCountResponse
    {
        /// <summary>
        /// The number of records deleted. Zero or more.
        /// </summary>
        [JsonPropertyName("deletedCount")]
        public int DeletedCount { get; set; } = 0;
    }
}
