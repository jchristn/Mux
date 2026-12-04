namespace Mux.Server.Administration
{
    using System;
    using Mux.Server.Models;

    /// <summary>
    /// A validation failure for one setting path. Codes: <c>UnknownSetting</c>, <c>InvalidType</c>, <c>OutOfRange</c>,
    /// <c>InvalidValue</c>, <c>Required</c>, <c>EnvironmentOverridden</c>, <c>ReadOnly</c>.
    /// <para>Thread safety: immutable.</para>
    /// </summary>
    public sealed class SettingsFieldError
    {
        #region Public-Members

        /// <summary>The setting path, for example <c>rest.port</c>; empty for the whole body.</summary>
        public string Field { get; }

        /// <summary>The stable code.</summary>
        public string Code { get; }

        /// <summary>The English message.</summary>
        public string Message { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="field">The path; null becomes empty.</param>
        /// <param name="code">The code; null becomes empty.</param>
        /// <param name="message">The message; null becomes empty.</param>
        public SettingsFieldError(string field, string code, string message)
        {
            Field = field ?? String.Empty;
            Code = code ?? String.Empty;
            Message = message ?? String.Empty;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// The wire form.
        /// </summary>
        /// <returns>A <see cref="FieldError"/>.</returns>
        public FieldError ToFieldError()
        {
            return new FieldError { Field = Field, Code = Code, Message = Message };
        }

        #endregion
    }
}
