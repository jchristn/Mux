namespace Mux.Core.Pricing
{
    using System;

    /// <summary>
    /// Raised by <see cref="PricingRefreshService.Refreshed"/> after a refresh attempt finishes, successful or not.
    /// </summary>
    public sealed class PricingRefreshedEventArgs : EventArgs
    {
        #region Public-Members

        /// <summary>The configuration directory that was refreshed. Never null.</summary>
        public string ConfigDirectory { get; }

        /// <summary>The outcome. Never null.</summary>
        public PricingRefreshResult Result { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingRefreshedEventArgs"/> class.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <param name="result">The outcome.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public PricingRefreshedEventArgs(string configDirectory, PricingRefreshResult result)
        {
            ConfigDirectory = configDirectory ?? throw new ArgumentNullException(nameof(configDirectory));
            Result = result ?? throw new ArgumentNullException(nameof(result));
        }

        #endregion
    }
}
