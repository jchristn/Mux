namespace Mux.Desktop.Views
{
    using Mux.Core.Telemetry;

    /// <summary>
    /// One row of the pricing window: a model name and its per-million-token prices.
    /// </summary>
    internal sealed class PricingRow
    {
        /// <summary>
        /// Create a row.
        /// </summary>
        /// <param name="model">The model name; null becomes empty.</param>
        /// <param name="pricing">The prices; null becomes an empty <see cref="ModelPricing"/>.</param>
        public PricingRow(string model, ModelPricing pricing)
        {
            Model = model ?? string.Empty;
            Pricing = pricing ?? new ModelPricing();
        }

        /// <summary>
        /// The model name. Never null.
        /// </summary>
        public string Model { get; set; }

        /// <summary>
        /// The prices for the model. Never null.
        /// </summary>
        public ModelPricing Pricing { get; }
    }
}
