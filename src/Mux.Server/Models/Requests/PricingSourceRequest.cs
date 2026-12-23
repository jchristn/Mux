namespace Mux.Server.Models
{
    /// <summary>
    /// The body of <c>PUT /v3.0/api/pricing/source</c>: the pricing provider to use and whether to refresh it at once.
    /// </summary>
    public sealed class PricingSourceRequest
    {
        /// <summary>The provider's registry name, for example <c>file</c> or <c>weathertop</c>. Required.</summary>
        public string Source { get; set; } = string.Empty;

        /// <summary>Whether to refresh a remote source right after switching. Defaults to true.</summary>
        public bool Refresh { get; set; } = true;
    }
}
