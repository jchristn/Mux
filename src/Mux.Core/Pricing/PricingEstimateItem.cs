namespace Mux.Core.Pricing
{
    using System;

    /// <summary>
    /// One usage record to price with <see cref="IPricingProvider.EstimateAsync"/>. Token buckets are disjoint: count each
    /// token once, in the most specific bucket.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class PricingEstimateItem
    {
        #region Private-Members

        private string _Provider = String.Empty;
        private string _Model = String.Empty;
        private long _InputTokens = 0;
        private long _CacheReadTokens = 0;
        private long _CacheWriteTokens = 0;
        private long _OutputTokens = 0;

        #endregion

        #region Public-Members

        /// <summary>Your own reference, echoed back. May be null.</summary>
        public string? Id { get; set; }

        /// <summary>The upstream provider that billed the usage, for example <c>anthropic</c>. Never null.</summary>
        public string Provider
        {
            get => _Provider;
            set => _Provider = (value ?? String.Empty).Trim().ToLowerInvariant();
        }

        /// <summary>The model id. Never null.</summary>
        public string Model
        {
            get => _Model;
            set => _Model = (value ?? String.Empty).Trim();
        }

        /// <summary>When the usage happened, in UTC, or null for now.</summary>
        public DateTime? TimestampUtc { get; set; }

        /// <summary>Uncached input tokens. Negative values become 0.</summary>
        public long InputTokens
        {
            get => _InputTokens;
            set => _InputTokens = Math.Max(0, value);
        }

        /// <summary>Cache-read input tokens. Negative values become 0.</summary>
        public long CacheReadTokens
        {
            get => _CacheReadTokens;
            set => _CacheReadTokens = Math.Max(0, value);
        }

        /// <summary>Cache-write (five-minute) input tokens. Negative values become 0.</summary>
        public long CacheWriteTokens
        {
            get => _CacheWriteTokens;
            set => _CacheWriteTokens = Math.Max(0, value);
        }

        /// <summary>Output tokens. Negative values become 0.</summary>
        public long OutputTokens
        {
            get => _OutputTokens;
            set => _OutputTokens = Math.Max(0, value);
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingEstimateItem"/> class.
        /// </summary>
        public PricingEstimateItem()
        {
        }

        #endregion
    }
}
