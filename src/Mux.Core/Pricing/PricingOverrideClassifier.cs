namespace Mux.Core.Pricing
{
    using System;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Tells a <c>pricing.json</c> entry the user set apart from a curated default that was only seeded: an entry is a
    /// user override when its model has no curated default or any of its rates differs from the default by more than a
    /// rounding error. Only user overrides are applied on top of a pricing provider, so seeded defaults never mask live
    /// prices.
    /// <para>Thread safety: stateless; safe for concurrent use.</para>
    /// </summary>
    public static class PricingOverrideClassifier
    {
        #region Private-Members

        private const double Tolerance = 0.0000005;
        private static readonly Lazy<PricingTable> _Defaults = new Lazy<PricingTable>(DefaultPricing.Build);

        #endregion

        #region Public-Methods

        /// <summary>
        /// Whether an entry is a user override.
        /// </summary>
        /// <param name="model">The model id. Null or blank is never an override.</param>
        /// <param name="pricing">The entry's rates. Null is never an override.</param>
        /// <returns>True when the user set or changed the entry.</returns>
        public static bool IsOverride(string? model, ModelPricing? pricing)
        {
            if (String.IsNullOrWhiteSpace(model) || pricing == null) return false;
            if (!_Defaults.Value.Models.TryGetValue(model, out ModelPricing? seeded) || seeded == null) return true;
            return !Same(seeded.InputPerMTok, pricing.InputPerMTok)
                || !Same(seeded.CachedInputPerMTok, pricing.CachedInputPerMTok)
                || !Same(seeded.OutputPerMTok, pricing.OutputPerMTok);
        }

        #endregion

        #region Private-Methods

        private static bool Same(double a, double b)
        {
            return Math.Abs(a - b) <= Tolerance;
        }

        #endregion
    }
}
