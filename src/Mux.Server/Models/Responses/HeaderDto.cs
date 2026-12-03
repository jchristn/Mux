namespace Mux.Server.Models
{
    /// <summary>One HTTP header entry for an endpoint. The value is blanked on read; a blank value on write preserves the stored value for that key.</summary>
    public sealed class HeaderDto
    {
        /// <summary>Header name.</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>Header value (blank on read; blank on write preserves the stored value).</summary>
        public string Value { get; set; } = string.Empty;

        /// <summary>Whether a value is stored for this header (read-only indicator).</summary>
        public bool ValueSet { get; set; }
    }
}
