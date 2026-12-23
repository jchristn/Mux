namespace Mux.Core.Models
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Settings for update checks. <see cref="AutoCheck"/> decides whether mux looks for a new release once a day in
    /// the background: <c>auto</c> (the default) checks only for installs made by the one-line installer, <c>on</c>
    /// checks for every install, and <c>off</c> never checks. The environment variable <c>MUX_NO_UPDATE=1</c> turns
    /// background checks off whatever this says. A check never installs anything; <c>mux update</c> does.
    /// <para>Thread safety: not thread-safe; treat an instance as immutable once shared.</para>
    /// </summary>
    public class UpdateSettings
    {
        #region Private-Members

        private string _AutoCheck = AutoCheckAuto;

        #endregion

        #region Public-Members

        /// <summary>Check in the background only for one-line installs.</summary>
        public const string AutoCheckAuto = "auto";

        /// <summary>Check in the background for every install.</summary>
        public const string AutoCheckOn = "on";

        /// <summary>Never check in the background.</summary>
        public const string AutoCheckOff = "off";

        /// <summary>
        /// When background update checks run: <c>auto</c>, <c>on</c>, or <c>off</c>. Case is ignored; any other value,
        /// including null, becomes <c>auto</c>. Defaults to <c>auto</c>.
        /// </summary>
        [JsonPropertyName("autoCheck")]
        public string AutoCheck
        {
            get => _AutoCheck;
            set => _AutoCheck = Normalize(value);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// A copy of these settings.
        /// </summary>
        /// <returns>The copy.</returns>
        public UpdateSettings Clone()
        {
            return new UpdateSettings { AutoCheck = AutoCheck };
        }

        #endregion

        #region Private-Methods

        private static string Normalize(string? value)
        {
            string trimmed = (value ?? string.Empty).Trim().ToLowerInvariant();
            if (string.Equals(trimmed, AutoCheckOn, StringComparison.Ordinal)) return AutoCheckOn;
            if (string.Equals(trimmed, AutoCheckOff, StringComparison.Ordinal)) return AutoCheckOff;
            return AutoCheckAuto;
        }

        #endregion
    }
}
