namespace Mux.Server.Models
{
    /// <summary>
    /// One model's pricing in <c>pricing.json</c>, in US dollars per million tokens.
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
    }
}
