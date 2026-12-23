namespace Mux.Core.Pricing
{
    using System;
    using Mux.Core.Models;

    /// <summary>
    /// What a pricing provider needs to fetch prices: the pricing settings and the configuration directory.
    /// <para>Thread safety: immutable after construction.</para>
    /// </summary>
    public sealed class PricingFetchRequest
    {
        #region Public-Members

        /// <summary>The pricing settings. Never null.</summary>
        public PricingSettings Settings { get; }

        /// <summary>The configuration directory (for providers that read local files). Never null.</summary>
        public string ConfigDirectory { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingFetchRequest"/> class.
        /// </summary>
        /// <param name="settings">The pricing settings.</param>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentNullException"><paramref name="settings"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public PricingFetchRequest(PricingSettings settings, string configDirectory)
        {
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            if (String.IsNullOrWhiteSpace(configDirectory)) throw new ArgumentException("The configuration directory is required.", nameof(configDirectory));
            ConfigDirectory = configDirectory;
        }

        #endregion
    }
}
