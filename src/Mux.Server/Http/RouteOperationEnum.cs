namespace Mux.Server.Http
{
    /// <summary>
    /// The operation class every route declares in the <see cref="RouteOperationMap"/> (AUTH-10). It labels audit and
    /// request history entries and the OpenAPI document; it never restricts a caller (the parity rule), except where
    /// <c>cloud.allowRemoteToolApproval</c> applies.
    /// </summary>
    public enum RouteOperationEnum
    {
        /// <summary>Reads state without changing it.</summary>
        Read,

        /// <summary>Creates, changes, or deletes stored configuration or data.</summary>
        Write,

        /// <summary>Runs something: a chat, a model load, a tool approval, a process stop, a skill script.</summary>
        Execute,

        /// <summary>Changes how the server itself is reached or secured: sign-in, tickets, Mux Cloud account, settings.</summary>
        Admin
    }
}
