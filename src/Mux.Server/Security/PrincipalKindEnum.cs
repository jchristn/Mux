namespace Mux.Server.Security
{
    /// <summary>
    /// Who is calling the local server. Mux has one user, so the principal is the holder of the local API key, reached
    /// either directly or through the Mux Cloud relay (whose tunnel forwarder presents the key). Tenants and roles do not
    /// apply (D11).
    /// </summary>
    public enum PrincipalKindEnum
    {
        /// <summary>Not authenticated.</summary>
        None,

        /// <summary>The local API key holder: the dashboard, VS Code, the CLI, or automation on this machine.</summary>
        LocalKey,

        /// <summary>A request relayed by Mux Cloud from the user's browser or phone.</summary>
        CloudRelay
    }
}
