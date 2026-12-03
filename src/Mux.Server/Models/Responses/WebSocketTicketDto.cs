namespace Mux.Server.Models
{
    using System;

    /// <summary>
    /// Response of <c>POST /v3.0/api/ws-tickets</c>: a single-use ticket for one <c>/v3.0/ws</c> upgrade.
    /// </summary>
    public class WebSocketTicketDto
    {
        /// <summary>The ticket, sent as <c>/v3.0/ws?ticket=...</c>.</summary>
        public string Ticket { get; set; } = string.Empty;

        /// <summary>When the ticket stops being accepted, UTC (30 seconds after issue).</summary>
        public DateTime ExpiresUtc { get; set; }
    }
}
