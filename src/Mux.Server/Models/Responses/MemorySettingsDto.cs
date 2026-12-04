namespace Mux.Server.Models
{
    /// <summary>
    /// Answer of <c>GET /v3.0/api/memories/settings</c>: whether memory is on and which project the working directory
    /// maps to.
    /// </summary>
    public sealed class MemorySettingsDto
    {
        /// <summary>The working directory the project scope was resolved from.</summary>
        public string WorkingDirectory { get; set; } = string.Empty;

        /// <summary>The project key project-scoped memories are stored under.</summary>
        public string ProjectKey { get; set; } = string.Empty;

        /// <summary>Whether memory is enabled in settings (<c>memoryEnabled</c>).</summary>
        public bool Enabled { get; set; } = false;
    }
}
