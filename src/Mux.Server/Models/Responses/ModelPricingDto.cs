namespace Mux.Server.Models
{
    /// <summary>
    /// One model's effective price, in US dollars per million tokens, and where it came from. On writes only the rates are
    /// read; they are saved to <c>pricing.json</c>.
    /// </summary>
    public sealed class ModelPricingDto
    {
        /// <summary>The model id (the natural key; in the path on writes).</summary>
        public string ModelId { get; set; } = string.Empty;

        /// <summary>USD per million input tokens; 0 or more.</summary>
        public double InputPerMTok { get; set; }

        /// <summary>USD per million cached input tokens; 0 or more.</summary>
        public double CachedInputPerMTok { get; set; }

        /// <summary>USD per million output tokens; 0 or more.</summary>
        public double OutputPerMTok { get; set; }

        /// <summary>Where the price came from: <c>default</c>, <c>file</c>, <c>override</c>, or <c>provider</c>. Ignored on writes; null only on bodies sent by clients.</summary>
        public string? Origin { get; set; }

        /// <summary>For provider prices, the upstream provider whose rate applies (for example <c>anthropic</c>); otherwise null. Ignored on writes.</summary>
        public string? Upstream { get; set; }
    }
}
