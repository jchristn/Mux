namespace Mux.Core.Pricing
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.RegularExpressions;

    /// <summary>
    /// The pricing providers mux knows, by name. <see cref="Default"/> holds <c>file</c> and <c>weathertop</c>; a new
    /// provider is one <see cref="IPricingProvider"/> class plus one <see cref="Register"/> call, and every surface lists
    /// and selects it with no other change.
    /// <para>Thread safety: safe for concurrent use.</para>
    /// </summary>
    public sealed class PricingProviderRegistry
    {
        #region Private-Members

        private static readonly Regex _NamePattern = new Regex("^[a-z0-9][a-z0-9-]{0,39}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Lazy<PricingProviderRegistry> _Default = new Lazy<PricingProviderRegistry>(CreateDefault);
        private readonly object _Sync = new object();
        private readonly List<IPricingProvider> _Providers = new List<IPricingProvider>();

        #endregion

        #region Public-Members

        /// <summary>The process-wide registry with the built-in providers. Never null.</summary>
        public static PricingProviderRegistry Default => _Default.Value;

        /// <summary>The registered providers, in registration order. A snapshot; never null.</summary>
        public IReadOnlyList<IPricingProvider> Providers
        {
            get
            {
                lock (_Sync) { return _Providers.ToList(); }
            }
        }

        /// <summary>The registered names, in registration order. A snapshot; never null.</summary>
        public IReadOnlyList<string> Names
        {
            get
            {
                lock (_Sync) { return _Providers.Select(p => p.Name).ToList(); }
            }
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new, empty registry.
        /// </summary>
        public PricingProviderRegistry()
        {
        }

        /// <summary>
        /// A registry holding the built-in providers: <c>file</c> and <c>weathertop</c>.
        /// </summary>
        /// <returns>A new registry.</returns>
        public static PricingProviderRegistry CreateDefault()
        {
            PricingProviderRegistry registry = new PricingProviderRegistry();
            registry.Register(new FilePricingProvider());
            registry.Register(new WeathertopPricingProvider());
            return registry;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Add a provider, or replace the one registered under the same name.
        /// </summary>
        /// <param name="provider">The provider.</param>
        /// <exception cref="ArgumentNullException"><paramref name="provider"/> is null.</exception>
        /// <exception cref="ArgumentException">The provider's name is not lowercase letters, digits, and dashes (1 to 40 characters).</exception>
        public void Register(IPricingProvider provider)
        {
            if (provider == null) throw new ArgumentNullException(nameof(provider));
            if (provider.Name == null || !_NamePattern.IsMatch(provider.Name))
            {
                throw new ArgumentException("A pricing provider name must be 1 to 40 lowercase letters, digits, or dashes; got '" + provider.Name + "'.", nameof(provider));
            }

            lock (_Sync)
            {
                int index = _Providers.FindIndex(p => p.Name == provider.Name);
                if (index >= 0) _Providers[index] = provider;
                else _Providers.Add(provider);
            }
        }

        /// <summary>
        /// Find a provider by name, ignoring case.
        /// </summary>
        /// <param name="name">The name. Null or blank finds nothing.</param>
        /// <returns>The provider, or null.</returns>
        public IPricingProvider? Find(string? name)
        {
            if (String.IsNullOrWhiteSpace(name)) return null;
            string key = name.Trim();
            lock (_Sync)
            {
                return _Providers.FirstOrDefault(p => String.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase));
            }
        }

        /// <summary>
        /// Find a provider by name, ignoring case.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <returns>The provider.</returns>
        /// <exception cref="PricingProviderException">No provider is registered under the name (code <c>unknown_source</c>).</exception>
        public IPricingProvider Get(string? name)
        {
            IPricingProvider? provider = Find(name);
            if (provider == null)
            {
                throw new PricingProviderException("unknown_source", "No pricing provider is named '" + name + "'. Known: " + String.Join(", ", Names) + ".");
            }

            return provider;
        }

        #endregion
    }
}
