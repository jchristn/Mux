namespace Mux.Core.Pricing
{
    /// <summary>
    /// Where one model's price in the effective pricing table came from.
    /// </summary>
    public enum PricingEntrySourceEnum
    {
        /// <summary>A curated default seeded into <c>pricing.json</c> and not changed by the user.</summary>
        Default,

        /// <summary>An entry of <c>pricing.json</c> while the source is <c>file</c>.</summary>
        File,

        /// <summary>A <c>pricing.json</c> entry the user set, applied on top of a pricing provider.</summary>
        Override,

        /// <summary>The active pricing provider's cached snapshot.</summary>
        Provider
    }
}
