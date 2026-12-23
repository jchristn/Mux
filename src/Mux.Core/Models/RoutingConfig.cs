namespace Mux.Core.Models
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The contents of <c>routing.json</c>: named routing profiles and the one that is active. With no active profile
    /// (the default) every call uses the run's own endpoint, exactly as before routing existed.
    /// <para>Thread safety: not thread-safe; treat an instance as a value read from disk.</para>
    /// </summary>
    public class RoutingConfig
    {
        #region Private-Members

        private string? _ActiveProfile = null;
        private List<RoutingProfile> _Profiles = new List<RoutingProfile>();

        #endregion

        #region Public-Members

        /// <summary>The name of the active profile, or null (the default) for no routing. Trimmed.</summary>
        [JsonPropertyName("activeProfile")]
        public string? ActiveProfile
        {
            get => _ActiveProfile;
            set => _ActiveProfile = String.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        /// <summary>The profiles. Never null.</summary>
        [JsonPropertyName("profiles")]
        public List<RoutingProfile> Profiles
        {
            get => _Profiles;
            set => _Profiles = value ?? new List<RoutingProfile>();
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Find a profile by name, ignoring case.
        /// </summary>
        /// <param name="name">The name; null or blank finds nothing.</param>
        /// <returns>The profile, or null.</returns>
        public RoutingProfile? Find(string? name)
        {
            if (String.IsNullOrWhiteSpace(name)) return null;
            foreach (RoutingProfile profile in _Profiles)
            {
                if (profile != null && String.Equals(profile.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) return profile;
            }

            return null;
        }

        /// <summary>
        /// A deep copy.
        /// </summary>
        /// <returns>The copy.</returns>
        public RoutingConfig Clone()
        {
            RoutingConfig copy = new RoutingConfig { ActiveProfile = _ActiveProfile };
            foreach (RoutingProfile profile in _Profiles) if (profile != null) copy.Profiles.Add(profile.Clone());
            return copy;
        }

        #endregion
    }
}
