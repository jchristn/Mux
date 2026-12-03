namespace Mux.Server.Models
{
    /// <summary>
    /// A key/value session tag exposed to the dashboard filter controls.
    /// </summary>
    public class UsageTagDto
    {
        /// <summary>The normalized tag key.</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>The tag value.</summary>
        public string Value { get; set; } = string.Empty;
    }
}
