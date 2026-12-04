namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// One versioned schema step of <c>requests.db</c>: a version number, a description logged when it is applied, and
    /// the statements that apply it. Statements must be idempotent (<c>IF NOT EXISTS</c>) so several processes opening
    /// the same database at once can all run them.
    /// <para>Thread safety: immutable.</para>
    /// </summary>
    public sealed class SchemaMigration
    {
        #region Public-Members

        /// <summary>
        /// The version this step brings the schema to. Positive; versions are applied in ascending order.
        /// </summary>
        public int Version { get; }

        /// <summary>
        /// What the step does, recorded in <c>schema_version</c> and logged. Never null.
        /// </summary>
        public string Description { get; }

        /// <summary>
        /// The SQL statements, run in order inside one transaction. Never null.
        /// </summary>
        public IReadOnlyList<string> Statements { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="version">The version, 1 or more.</param>
        /// <param name="description">The description.</param>
        /// <param name="statements">The statements; at least one.</param>
        /// <exception cref="ArgumentOutOfRangeException">version is less than 1.</exception>
        /// <exception cref="ArgumentException">description is blank or statements is null or empty.</exception>
        public SchemaMigration(int version, string description, IReadOnlyList<string> statements)
        {
            if (version < 1) throw new ArgumentOutOfRangeException(nameof(version), "A schema version starts at 1.");
            if (String.IsNullOrWhiteSpace(description)) throw new ArgumentException("A migration needs a description.", nameof(description));
            if (statements == null || statements.Count == 0) throw new ArgumentException("A migration needs at least one statement.", nameof(statements));
            Version = version;
            Description = description;
            Statements = statements;
        }

        #endregion
    }
}
