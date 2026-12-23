namespace Mux.Core.Models
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// One routing rule: when its conditions hold, the call goes to <see cref="Endpoint"/>. Rules are checked in order
    /// and the first match wins.
    /// <para>Thread safety: not thread-safe; treat an instance as a value read from disk.</para>
    /// </summary>
    public class RoutingRule
    {
        #region Private-Members

        private string? _Name = null;
        private string _Endpoint = string.Empty;

        #endregion

        #region Public-Members

        /// <summary>An optional label shown in notices and usage records. Trimmed; blank means none.</summary>
        [JsonPropertyName("name"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Name
        {
            get => _Name;
            set => _Name = String.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        /// <summary>The conditions; null (or empty) makes this the catch-all rule.</summary>
        [JsonPropertyName("when"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public RoutingCondition? When { get; set; }

        /// <summary>The endpoint name (from <c>endpoints.json</c>) the call goes to. Trimmed; never null.</summary>
        [JsonPropertyName("endpoint")]
        public string Endpoint
        {
            get => _Endpoint;
            set => _Endpoint = value?.Trim() ?? string.Empty;
        }

        /// <summary>True when the rule has no conditions and so matches every call.</summary>
        [JsonIgnore]
        public bool IsCatchAll => When == null || When.IsEmpty;

        #endregion

        #region Public-Methods

        /// <summary>
        /// A deep copy.
        /// </summary>
        /// <returns>The copy.</returns>
        public RoutingRule Clone()
        {
            return new RoutingRule { Name = _Name, When = When?.Clone(), Endpoint = _Endpoint };
        }

        /// <summary>
        /// The label for notices and usage records: the name, or <c>#N</c> by its 1-based position (notices read it as
        /// "rule #N").
        /// </summary>
        /// <param name="index">The rule's 0-based position in its profile.</param>
        /// <returns>The label.</returns>
        public string Label(int index)
        {
            return _Name ?? "#" + (index + 1);
        }

        #endregion
    }
}
