namespace Mux.Server.Models
{
    using System;

    /// <summary>
    /// Response of <c>GET</c> and <c>POST /v3.0/api/session</c>: how the caller is authenticated.
    /// </summary>
    public class AuthSessionDto
    {
        /// <summary>Always true in a 200 response.</summary>
        public bool Authenticated { get; set; } = true;

        /// <summary>The scheme: <c>bearer</c>, <c>session</c>, or <c>ticket</c>.</summary>
        public string Scheme { get; set; } = string.Empty;

        /// <summary>When a session created by this call expires, UTC; null when no session was created.</summary>
        public DateTime? ExpiresUtc { get; set; }
    }
}
