namespace Mux.Server.Models
{
    /// <summary>
    /// A dashboard chat reply.
    /// </summary>
    public class ChatReply
    {
        /// <summary>Always "assistant".</summary>
        public string Role { get; set; } = "assistant";

        /// <summary>The session id the turn was persisted under (server-authored; the browser adopts it).</summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>Assistant text.</summary>
        public string Content { get; set; } = string.Empty;

        /// <summary>Endpoint the reply came from.</summary>
        public string Endpoint { get; set; } = string.Empty;

        /// <summary>Model the reply came from.</summary>
        public string Model { get; set; } = string.Empty;

        /// <summary>Per-turn timing and token statistics.</summary>
        public ChatStats Stats { get; set; } = new ChatStats();
    }
}
