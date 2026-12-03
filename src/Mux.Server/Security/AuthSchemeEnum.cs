namespace Mux.Server.Security
{
    /// <summary>
    /// How a request to the local server authenticated.
    /// </summary>
    public enum AuthSchemeEnum
    {
        /// <summary>No credential was presented, or the one presented was rejected.</summary>
        None,

        /// <summary>The API key as <c>Authorization: Bearer</c> (native clients, VS Code, the Mux Cloud forwarder).</summary>
        Bearer,

        /// <summary>The dashboard's <c>HttpOnly</c> session cookie.</summary>
        Session,

        /// <summary>A single-use WebSocket ticket on the <c>/v3.0/ws</c> upgrade.</summary>
        Ticket
    }
}
