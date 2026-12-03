namespace Mux.Server.Models
{
    /// <summary>
    /// Body of <c>POST /v3.0/api/session</c>: sign the dashboard in with exactly one of a bootstrap code or the API key.
    /// </summary>
    public class SessionSignInRequestDto
    {
        /// <summary>A single-use bootstrap code from the dashboard URL fragment, or null.</summary>
        public string? BootstrapCode { get; set; }

        /// <summary>The server's API key, typed by the user, or null.</summary>
        public string? ApiKey { get; set; }
    }
}
