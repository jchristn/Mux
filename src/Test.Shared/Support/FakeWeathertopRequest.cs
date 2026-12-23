namespace Test.Shared.Support
{
    /// <summary>
    /// One request <see cref="FakeWeathertopServer"/> received.
    /// </summary>
    public sealed class FakeWeathertopRequest
    {
        /// <summary>The method, for example GET.</summary>
        public string Method { get; set; } = string.Empty;

        /// <summary>The route key: method, path, and the <c>provider</c> query when present (for example <c>GET /v1/rates?provider=openai</c>).</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>The raw query string, without the leading question mark; empty when none.</summary>
        public string Query { get; set; } = string.Empty;

        /// <summary>The request body; empty for GET.</summary>
        public string Body { get; set; } = string.Empty;

        /// <summary>The User-Agent header, or null.</summary>
        public string? UserAgent { get; set; }

        /// <summary>The Accept header, or null.</summary>
        public string? Accept { get; set; }
    }
}
