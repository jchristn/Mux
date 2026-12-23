namespace Mux.Desktop.Services
{
    using System;
    using System.Globalization;
    using Mux.Core.Setup;
    using Mux.Desktop.I18n;

    /// <summary>
    /// What the desktop app says about an update check: the dialog for Help, Check for Updates, and the line in the
    /// About window. The desktop app shows updates and opens the release page; it never installs. Text comes from the
    /// shared catalog (<c>desktop-shell.json</c>, <c>update.*</c>).
    /// <para>Thread safety: immutable after <see cref="For"/> returns.</para>
    /// </summary>
    public sealed class UpdatePrompt
    {
        #region Public-Members

        /// <summary>The dialog title. Never null.</summary>
        public string Title { get; private set; } = string.Empty;

        /// <summary>The dialog message. Never null.</summary>
        public string Message { get; private set; } = string.Empty;

        /// <summary>The page the dialog's button opens, or null when there is nothing to open (up to date, or failed).</summary>
        public string? Url { get; private set; } = null;

        /// <summary>The About window's update line. Never null.</summary>
        public string AboutLine { get; private set; } = string.Empty;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Describe a check result.
        /// </summary>
        /// <param name="result">The result. Required.</param>
        /// <param name="localization">The desktop's localization service. Required.</param>
        /// <returns>The prompt.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static UpdatePrompt For(UpdateCheckResult result, ILocalizationService localization)
        {
            ArgumentNullException.ThrowIfNull(result);
            ArgumentNullException.ThrowIfNull(localization);
            Func<string, object?[], string> t = (key, args) => string.Format(CultureInfo.CurrentCulture, localization.Get(key), args);
            UpdatePrompt prompt = new UpdatePrompt();
            if (result.UpdateAvailable && !string.IsNullOrEmpty(result.LatestVersion))
            {
                string how = result.UpdateCommand != null
                    ? t("update.howCommand", new object?[] { result.UpdateCommand })
                    : t("update.howDownload", Array.Empty<object?>());
                prompt.Title = t("update.availableTitle", Array.Empty<object?>());
                prompt.Message = t("update.availableMessage", new object?[] { result.LatestVersion, result.CurrentVersion }) + " " + how;
                prompt.Url = result.ReleaseUrl ?? ReleaseFeed.DefaultBaseUrl + "/latest";
                prompt.AboutLine = t("update.aboutAvailable", new object?[] { result.LatestVersion });
                return prompt;
            }

            if (result.Error != null && result.LatestVersion == null)
            {
                prompt.Title = t("update.failedTitle", Array.Empty<object?>());
                prompt.Message = t("update.failedMessage", new object?[] { result.Error });
                prompt.AboutLine = t("update.aboutUnknown", Array.Empty<object?>());
                return prompt;
            }

            prompt.Title = t("update.currentTitle", Array.Empty<object?>());
            prompt.Message = t("update.currentMessage", new object?[] { result.CurrentVersion });
            prompt.AboutLine = result.LatestVersion == null ? t("update.aboutUnknown", Array.Empty<object?>()) : t("update.aboutCurrent", Array.Empty<object?>());
            return prompt;
        }

        #endregion
    }
}
