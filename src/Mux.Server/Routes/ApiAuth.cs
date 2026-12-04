namespace Mux.Server.Routes
{
    using Mux.Core.Security;
    using Mux.Server.Security;
    using WatsonWebserver.Core;

    /// <summary>
    /// Route-level authentication check. The server always has an API key (it never runs open). The request was already
    /// authenticated by <see cref="LocalServerSecurity.PreRoute"/> (bearer key or dashboard session cookie); this reads
    /// that outcome. A context that did not pass through the gate falls back to a constant-time bearer comparison.
    /// </summary>
    internal static class ApiAuth
    {
        /// <summary>
        /// Authorize a request. On failure, sets a 401 status on the response and returns false.
        /// </summary>
        /// <param name="ctx">Watson HTTP context.</param>
        /// <param name="apiKey">The configured key, used only when the request has no gate state.</param>
        /// <returns>True when authorized.</returns>
        public static bool Authorize(HttpContextBase ctx, string? apiKey)
        {
            RequestContext? state = LocalServerSecurity.StateOf(ctx);
            bool ok = state != null ? state.Authenticated : SecretComparer.Equal(LocalServerSecurity.BearerOf(ctx), apiKey);
            if (ok) return true;
            ctx.Response.StatusCode = 401;
            return false;
        }
    }
}
