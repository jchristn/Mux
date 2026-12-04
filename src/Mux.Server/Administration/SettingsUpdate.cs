namespace Mux.Server.Administration
{
    using System.Collections.Generic;

    /// <summary>
    /// The outcome of validating a settings body: the changes to apply and the errors. Nothing is applied when any error
    /// is present.
    /// <para>Thread safety: not thread safe; owned by one request.</para>
    /// </summary>
    public sealed class SettingsUpdate
    {
        /// <summary>The validated changes, one per field that differs from its saved value.</summary>
        public List<SettingsChange> Changes { get; } = new List<SettingsChange>();

        /// <summary>The validation errors.</summary>
        public List<SettingsFieldError> Errors { get; } = new List<SettingsFieldError>();

        /// <summary>Whether the body validated.</summary>
        public bool IsValid => Errors.Count == 0;
    }
}
