namespace Test.Shared.Support
{
    using System;
    using System.Net.WebSockets;

    /// <summary>
    /// WebSocket helpers for tests against the local server, which accepts the API key only as an
    /// <c>Authorization: Bearer</c> header (or a single-use ticket), never in the URL.
    /// </summary>
    public static class TestWebSockets
    {
        /// <summary>
        /// Add <c>Authorization: Bearer key</c> to a client socket before it connects.
        /// </summary>
        /// <param name="socket">The socket.</param>
        /// <param name="key">The API key.</param>
        /// <returns>The same socket, for chaining into <c>ConnectAsync</c>.</returns>
        /// <exception cref="ArgumentNullException">socket is null.</exception>
        public static ClientWebSocket Bearer(ClientWebSocket socket, string key)
        {
            if (socket == null) throw new ArgumentNullException(nameof(socket));
            socket.Options.SetRequestHeader("Authorization", "Bearer " + key);
            return socket;
        }
    }
}
