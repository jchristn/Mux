namespace Mux.Server.Models
{
    using Mux.Core.Models;

    /// <summary>
    /// The Mux Cloud portion of the editable settings. The machine secret is never returned; signing in and out goes
    /// through <c>POST /v3.0/api/cloud/login</c> and <c>/logout</c>.
    /// </summary>
    public class CloudSettingsDto
    {
        /// <summary>Whether this machine connects to Mux Cloud (only effective once signed in).</summary>
        public bool Enabled { get; set; }

        /// <summary>Mux Cloud server URL.</summary>
        public string ServerUrl { get; set; } = MuxCloud.Protocol.TunnelProtocol.DefaultServerUrl;

        /// <summary>Machine display name, or null for the host name.</summary>
        public string? MachineName { get; set; }

        /// <summary>Read only: enrolled machine id, or null.</summary>
        public string? MachineId { get; set; }

        /// <summary>Read only: account email, or null.</summary>
        public string? AccountEmail { get; set; }

        /// <summary>Read only: whether a machine secret is stored (the value is never returned).</summary>
        public bool MachineSecretSet { get; set; }

        /// <summary>Whether remote users may approve tools on this machine. Default true.</summary>
        public bool AllowRemoteToolApproval { get; set; } = true;

        /// <summary>Heartbeat interval in seconds (5-300).</summary>
        public int HeartbeatSeconds { get; set; } = 20;

        /// <summary>Largest reconnect delay in seconds (5-3600).</summary>
        public int ReconnectMaxDelaySeconds { get; set; } = 60;

        /// <summary>Accept invalid TLS certificates from a self-hosted server.</summary>
        public bool AllowInvalidCertificates { get; set; }
    }
}
