namespace Mux.Server.Administration
{
    using System.Collections.Generic;

    /// <summary>
    /// The audit event types the local server records. Names are <c>area.action</c> in lower snake case and never
    /// change meaning once published.
    /// </summary>
    public static class AuditEventTypes
    {
        #region Public-Members

        /// <summary>The dashboard signed in (a bootstrap code or the typed key was exchanged for a session).</summary>
        public const string SignIn = "auth.sign_in";

        /// <summary>The dashboard signed out.</summary>
        public const string SignOut = "auth.sign_out";

        /// <summary>A request or a sign-in presented a missing or wrong credential (401).</summary>
        public const string AuthFailure = "auth.failure";

        /// <summary>A source was refused for too many failed authentication attempts (429).</summary>
        public const string AuthRateLimited = "auth.rate_limited";

        /// <summary>A WebSocket upgrade was refused (closed with 1008).</summary>
        public const string WebSocketDenied = "auth.websocket_denied";

        /// <summary>An authenticated request was denied (403), for example a remote tool approval while remote approval is off.</summary>
        public const string AccessDenied = "access.denied";

        /// <summary>The local API key (<c>rest.apiKey</c>) changed.</summary>
        public const string KeyChanged = "auth.key_changed";

        /// <summary>Settings changed; the detail lists the setting paths, never values.</summary>
        public const string SettingsUpdated = "settings.update";

        /// <summary>A server restart was requested.</summary>
        public const string ServerRestart = "server.restart";

        /// <summary>This machine signed in to Mux Cloud.</summary>
        public const string CloudSignIn = "cloud.sign_in";

        /// <summary>This machine signed out of Mux Cloud.</summary>
        public const string CloudSignOut = "cloud.sign_out";

        /// <summary>Endpoint sync was turned on.</summary>
        public const string SyncEnabled = "sync.enable";

        /// <summary>Endpoint sync was turned off.</summary>
        public const string SyncDisabled = "sync.disable";

        /// <summary>The endpoint sync key was unlocked on this machine.</summary>
        public const string SyncUnlocked = "sync.unlock";

        /// <summary>Endpoint sync was reset.</summary>
        public const string SyncReset = "sync.reset";

        /// <summary>The endpoints were exported with their secrets in clear (<c>POST /v3.0/api/endpoints/export/unmasked</c>).</summary>
        public const string EndpointsExportedUnmasked = "endpoints.export_unmasked";

        /// <summary>Audit records were deleted (recorded after the delete, so the log shows it was trimmed).</summary>
        public const string AuditDeleted = "audit.delete";

        /// <summary>Every event type, in documentation order.</summary>
        public static IReadOnlyList<string> All { get; } = new List<string>
        {
            SignIn, SignOut, AuthFailure, AuthRateLimited, WebSocketDenied, AccessDenied, KeyChanged, SettingsUpdated,
            ServerRestart, CloudSignIn, CloudSignOut, SyncEnabled, SyncDisabled, SyncUnlocked, SyncReset, EndpointsExportedUnmasked, AuditDeleted
        };

        #endregion
    }
}
