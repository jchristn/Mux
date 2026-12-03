namespace Mux.Core.Enums
{
    using System.Runtime.Serialization;

    /// <summary>
    /// Where an endpoint change came from, recorded on every <see cref="Mux.Core.Endpoints.EndpointChangeSet"/> so the
    /// sync engine can tell its own applied changes from the user's.
    /// </summary>
    public enum EndpointChangeOriginEnum
    {
        /// <summary>An in-process surface on this machine (the TUI, the desktop app, the CLI).</summary>
        [EnumMember(Value = "local")]
        Local,

        /// <summary>The local REST API (the web dashboard, VS Code, scripts).</summary>
        [EnumMember(Value = "rest")]
        Rest,

        /// <summary>The REST API reached through the Mux Cloud relay (a browser or phone).</summary>
        [EnumMember(Value = "relay")]
        Relay,

        /// <summary>A change applied by endpoint sync from another machine.</summary>
        [EnumMember(Value = "sync")]
        Sync,

        /// <summary>A change found in the file itself (a hand edit or another process).</summary>
        [EnumMember(Value = "file")]
        File
    }
}
