namespace Mux.Server.Models
{
    using Mux.Core.Models;

    /// <summary>
    /// The REST-server portion of the editable settings, with the API key masked (never returned in
    /// plaintext).
    /// </summary>
    public class RestSettingsDto
    {
        /// <summary>Bind host.</summary>
        public string Hostname { get; set; } = "127.0.0.1";

        /// <summary>Bind port.</summary>
        public int Port { get; set; } = 8710;

        /// <summary>Bind with SSL.</summary>
        public bool Ssl { get; set; }

        /// <summary>CORS allow-origin.</summary>
        public string CorsAllowOrigin { get; set; } = "*";

        /// <summary>Whether an API key is set (read side; the value is never returned).</summary>
        public bool ApiKeySet { get; set; }

        /// <summary>Write side only: a new API key to set. Ignored on read; ignored on write when blank.</summary>
        public string? ApiKey { get; set; }
    }
}
