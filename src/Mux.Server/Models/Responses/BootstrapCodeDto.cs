namespace Mux.Server.Models
{
    using System;

    /// <summary>
    /// Response of <c>POST /v3.0/api/bootstrap-codes</c>: a single-use code that signs a browser in to the dashboard.
    /// </summary>
    public class BootstrapCodeDto
    {
        /// <summary>The code.</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>When the code stops being accepted, UTC (60 seconds after issue).</summary>
        public DateTime ExpiresUtc { get; set; }

        /// <summary>The dashboard path to open, with the code in the fragment: <c>/dashboard#code=...</c>.</summary>
        public string DashboardPath { get; set; } = string.Empty;
    }
}
