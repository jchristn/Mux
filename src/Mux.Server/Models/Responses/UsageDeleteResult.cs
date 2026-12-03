namespace Mux.Server.Models
{
    /// <summary>
    /// The result of deleting one or more usage events.
    /// </summary>
    public class UsageDeleteResult
    {
        /// <summary>The number of rows deleted (0 or 1 for a single-id delete).</summary>
        public int Deleted { get; set; }
    }
}
