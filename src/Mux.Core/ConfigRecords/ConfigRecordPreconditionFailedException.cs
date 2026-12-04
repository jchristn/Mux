namespace Mux.Core.ConfigRecords
{
    using System;

    /// <summary>
    /// Thrown when a change names the revision of a configuration record the caller last saw and the record has
    /// changed since. Nothing is written. A REST route maps it to <c>412</c>.
    /// </summary>
    public class ConfigRecordPreconditionFailedException : InvalidOperationException
    {
        /// <summary>The record id.</summary>
        public string Id { get; }

        /// <summary>The revision the caller sent.</summary>
        public string Expected { get; }

        /// <summary>The record's revision now.</summary>
        public string Actual { get; }

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="id">The record id.</param>
        /// <param name="expected">The revision the caller sent.</param>
        /// <param name="actual">The record's revision now.</param>
        public ConfigRecordPreconditionFailedException(string id, string expected, string actual)
            : base("The record '" + (id ?? string.Empty) + "' changed since revision '" + (expected ?? string.Empty) + "'; reload it and try again.")
        {
            Id = id ?? string.Empty;
            Expected = expected ?? string.Empty;
            Actual = actual ?? string.Empty;
        }
    }
}
