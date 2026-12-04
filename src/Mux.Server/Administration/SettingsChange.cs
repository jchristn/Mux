namespace Mux.Server.Administration
{
    using System;

    /// <summary>
    /// One validated change of a <see cref="SettingsUpdate"/>: the field and its parsed new value.
    /// <para>Thread safety: immutable.</para>
    /// </summary>
    public sealed class SettingsChange
    {
        #region Public-Members

        /// <summary>The field.</summary>
        public SettingsField Field { get; }

        /// <summary>The parsed value (string, long, double, bool, or a list of strings).</summary>
        public object? Value { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="field">The field.</param>
        /// <param name="value">The parsed value.</param>
        /// <exception cref="ArgumentNullException">field is null.</exception>
        public SettingsChange(SettingsField field, object? value)
        {
            Field = field ?? throw new ArgumentNullException(nameof(field));
            Value = value;
        }

        #endregion
    }
}
