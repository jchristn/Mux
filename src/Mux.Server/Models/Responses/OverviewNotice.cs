namespace Mux.Server.Models
{
    /// <summary>A derived notice on the overview: a severity plus a short message.</summary>
    public class OverviewNotice
    {
        /// <summary>Severity: info, warning, or success.</summary>
        public string Level { get; set; } = "info";

        /// <summary>The message text.</summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>Create a notice.</summary>
        /// <param name="level">Severity.</param>
        /// <param name="text">Message.</param>
        public OverviewNotice(string level, string text) { Level = level; Text = text; }
    }
}
