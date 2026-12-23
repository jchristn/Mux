namespace Mux.Core.Pricing.Weathertop
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using Mux.Core.Telemetry;

    /// <summary>
    /// Turns a Weathertop rate card into mux's per-million-token <see cref="ModelPricing"/>. Prices are parsed as
    /// <see cref="decimal"/> (never a binary float) and scaled from <c>per</c> units to one million tokens. The
    /// <c>input_tokens</c>, <c>cache_read_tokens</c>, and <c>output_tokens</c> buckets map to input, cached input, and
    /// output; a card with no cache-read price bills cached tokens at the input price. What the table cannot express
    /// (long-context tiers, variants, non-token units) is returned as notes.
    /// <para>Thread safety: stateless; safe for concurrent use.</para>
    /// </summary>
    public static class WeathertopRateMapper
    {
        #region Public-Members

        /// <summary>The uncached input bucket.</summary>
        public const string InputDimension = "input_tokens";

        /// <summary>The cache-read input bucket.</summary>
        public const string CacheReadDimension = "cache_read_tokens";

        /// <summary>The output bucket.</summary>
        public const string OutputDimension = "output_tokens";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Map one rate card.
        /// </summary>
        /// <param name="card">The rate card.</param>
        /// <param name="notes">What the result cannot express. Never null.</param>
        /// <returns>The price per million tokens, or null when the card prices neither input nor output tokens (for example a per-credit or per-request product).</returns>
        /// <exception cref="ArgumentNullException"><paramref name="card"/> is null.</exception>
        /// <exception cref="PricingProviderException">A price is not a non-negative decimal or <c>per</c> is not positive (code <c>malformed</c>).</exception>
        public static ModelPricing? Map(WeathertopRateCard card, out List<string> notes)
        {
            if (card == null) throw new ArgumentNullException(nameof(card));
            notes = new List<string>();
            List<WeathertopPriceComponent> prices = card.Version?.Prices ?? new List<WeathertopPriceComponent>();
            decimal? input = null;
            decimal? cached = null;
            decimal? output = null;
            foreach (WeathertopPriceComponent component in prices)
            {
                if (component == null) continue;
                string dimension = component.Dimension ?? String.Empty;
                bool known = dimension == InputDimension || dimension == CacheReadDimension || dimension == OutputDimension;
                if (!known) continue;
                if (!String.Equals(component.Unit ?? "tokens", "tokens", StringComparison.OrdinalIgnoreCase))
                {
                    notes.Add(dimension + " is priced per " + component.Unit + ", not per token; not applied.");
                    continue;
                }

                decimal perMillion = PerMillion(component.Price, component.Per, card.Model + " " + dimension);
                if (dimension == InputDimension) input = perMillion;
                else if (dimension == CacheReadDimension) cached = perMillion;
                else output = perMillion;

                foreach (WeathertopTier tier in component.Tiers ?? new List<WeathertopTier>())
                {
                    if (tier == null) continue;
                    decimal tierPrice = PerMillion(tier.Price, component.Per, card.Model + " " + dimension + " tier");
                    notes.Add("Above " + tier.AboveInputTokens.ToString(CultureInfo.InvariantCulture) + " input tokens, " + dimension + " costs $" + tierPrice.ToString("0.######", CultureInfo.InvariantCulture) + "/Mtok; the base price is used.");
                }
            }

            int variants = card.Version?.Variants?.Count(v => v != null) ?? 0;
            if (variants > 0)
            {
                notes.Add(variants.ToString(CultureInfo.InvariantCulture) + " price variant(s) (batch, service tier, region) exist; the standard price is used.");
            }

            if (input == null && output == null) return null;
            decimal inputPrice = input ?? 0m;
            return new ModelPricing((double)inputPrice, (double)(cached ?? inputPrice), (double)(output ?? 0m));
        }

        /// <summary>
        /// Parse a decimal price string and scale it to US dollars per million units.
        /// </summary>
        /// <param name="price">The price string, for example <c>"2.50"</c>.</param>
        /// <param name="per">How many units the price covers. Must be positive.</param>
        /// <param name="what">What is being parsed, for the error message.</param>
        /// <returns>The price per million units.</returns>
        /// <exception cref="PricingProviderException">The price is missing, not a decimal, or negative, or <paramref name="per"/> is not positive (code <c>malformed</c>).</exception>
        public static decimal PerMillion(string? price, long per, string what)
        {
            if (per <= 0) throw new PricingProviderException("malformed", "Weathertop sent per = " + per + " for " + what + ".");
            if (String.IsNullOrWhiteSpace(price)
                || !Decimal.TryParse(price.Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out decimal value)
                || value < 0m)
            {
                throw new PricingProviderException("malformed", "Weathertop sent the price '" + price + "' for " + what + "; expected a non-negative decimal string.");
            }

            try
            {
                return value * 1_000_000m / per;
            }
            catch (OverflowException ex)
            {
                throw new PricingProviderException("malformed", "Weathertop sent the out-of-range price '" + price + "' for " + what + ".", null, ex);
            }
        }

        #endregion
    }
}
