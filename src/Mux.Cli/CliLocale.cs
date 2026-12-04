namespace Mux.Cli
{
    using System;
    using Mux.Core.Settings;
    using Mux.Localization;

    /// <summary>
    /// Chooses the interface language for one CLI or TUI invocation: <c>MUX_LOCALE</c>, the <c>locale</c> setting,
    /// <c>LC_ALL</c>, <c>LC_MESSAGES</c>, <c>LANG</c>, then the operating system (<see cref="LocaleResolver"/>).
    /// Human-readable text follows it; JSON, JSONL, and logs never do.
    /// </summary>
    internal static class CliLocale
    {
        /// <summary>
        /// Resolve the locale and make it current (<see cref="Loc.SetLocale"/>). Never throws: an unreadable settings
        /// file only skips the setting.
        /// </summary>
        /// <param name="configDirectoryOverride">The <c>--config-dir</c> value, or null for the default directory.</param>
        /// <returns>The translator now current.</returns>
        internal static Translator Apply(string? configDirectoryOverride)
        {
            string? configured = null;
            try
            {
                using IDisposable scope = SettingsLoader.PushConfigDirectoryOverride(configDirectoryOverride);
                configured = SettingsLoader.LoadSettings().Locale;
            }
            catch (Exception)
            {
                // A broken settings file is reported by the command that needs it; the language falls back.
            }

            return Loc.SetLocale(LocaleResolver.Resolve(configured));
        }
    }
}
