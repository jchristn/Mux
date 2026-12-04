namespace Mux.Core.ConfigRecords
{
    using System;

    /// <summary>
    /// Thrown when a configuration change would break a uniqueness rule: two records with the same name (for types
    /// whose names are unique, compared case-insensitively) or the same id. A REST route maps it to <c>409</c>.
    /// </summary>
    public class ConfigRecordConflictException : InvalidOperationException
    {
        /// <summary>The conflicting name or id.</summary>
        public string Value { get; }

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="value">The conflicting name or id.</param>
        /// <param name="message">What conflicts, for the user.</param>
        public ConfigRecordConflictException(string value, string message)
            : base(message)
        {
            Value = value ?? string.Empty;
        }
    }
}
