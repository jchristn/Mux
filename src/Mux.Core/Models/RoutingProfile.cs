namespace Mux.Core.Models
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// A named list of routing rules in <c>routing.json</c>, chosen with <c>/routing &lt;name&gt;</c>, <c>--routing
    /// &lt;name&gt;</c>, or the <c>activeProfile</c> field.
    /// <para>Thread safety: not thread-safe; treat an instance as a value read from disk.</para>
    /// </summary>
    public class RoutingProfile
    {
        #region Private-Members

        private string _Name = string.Empty;
        private string? _Description = null;
        private List<RoutingRule> _Rules = new List<RoutingRule>();

        #endregion

        #region Public-Members

        /// <summary>The profile name, unique in the file (compared without case). Trimmed; never null.</summary>
        [JsonPropertyName("name")]
        public string Name
        {
            get => _Name;
            set => _Name = value?.Trim() ?? string.Empty;
        }

        /// <summary>An optional description. Trimmed; blank means none.</summary>
        [JsonPropertyName("description"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Description
        {
            get => _Description;
            set => _Description = String.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        /// <summary>The rules, in order; the first match wins. Never null.</summary>
        [JsonPropertyName("rules")]
        public List<RoutingRule> Rules
        {
            get => _Rules;
            set => _Rules = value ?? new List<RoutingRule>();
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// A deep copy.
        /// </summary>
        /// <returns>The copy.</returns>
        public RoutingProfile Clone()
        {
            RoutingProfile copy = new RoutingProfile { Name = _Name, Description = _Description };
            foreach (RoutingRule rule in _Rules) if (rule != null) copy.Rules.Add(rule.Clone());
            return copy;
        }

        #endregion
    }
}
