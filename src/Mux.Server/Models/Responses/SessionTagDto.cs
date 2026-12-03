namespace Mux.Server.Models
{
    /// <summary>
    /// A key/value session tag on the wire.
    /// </summary>
    public class SessionTagDto
    {
        /// <summary>The normalized tag key.</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>The tag value.</summary>
        public string Value { get; set; } = string.Empty;
    }
}
