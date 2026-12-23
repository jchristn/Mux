namespace Mux.Desktop.Services
{
    using System;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using Mux.Core.Pricing;
    using Mux.Core.Settings;
    using Mux.Desktop.I18n;

    /// <summary>
    /// The pricing source status line of the desktop pricing window, built without UI types so it can be tested.
    /// <para>Thread safety: stateless; safe for concurrent use.</para>
    /// </summary>
    public static class DesktopPricingStatus
    {
        #region Public-Methods

        /// <summary>
        /// Describe the configured pricing source and how fresh its prices are, in the active locale.
        /// </summary>
        /// <param name="service">The pricing service.</param>
        /// <returns>One or more lines; a short failure line when the configuration cannot be read.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> is null.</exception>
        public static string Describe(PricingService service)
        {
            if (service == null) throw new ArgumentNullException(nameof(service));
            PricingSourceStatus status;
            try
            {
                status = service.GetStatus();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ConfigFileJsonException)
            {
                return ex.Message;
            }

            StringBuilder text = new StringBuilder();
            if (!status.Remote)
            {
                text.Append(String.Format(CultureInfo.CurrentCulture, Localizer.T("pricing.status.file"), status.ModelCount));
            }
            else if (status.FetchedUtc == null)
            {
                text.Append(String.Format(CultureInfo.CurrentCulture, Localizer.T("pricing.status.never"), status.DisplayName));
            }
            else
            {
                text.Append(String.Format(
                    CultureInfo.CurrentCulture,
                    Localizer.T("pricing.status.provider"),
                    status.DisplayName,
                    status.ProviderModelCount,
                    status.FetchedUtc.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture),
                    status.OverrideCount));
                if (status.Stale) text.Append(' ').Append(Localizer.T("pricing.status.stale"));
            }

            if (!String.IsNullOrWhiteSpace(status.LastError)) text.AppendLine().Append(String.Format(CultureInfo.CurrentCulture, Localizer.T("pricing.status.error"), status.LastError));
            foreach (string notice in status.Notices)
            {
                text.AppendLine().Append(notice);
            }

            return text.ToString();
        }

        /// <summary>
        /// Build the effective pricing table, or null when the configuration cannot be read.
        /// </summary>
        /// <param name="service">The pricing service.</param>
        /// <returns>The effective pricing, or null.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="service"/> is null.</exception>
        public static EffectivePricing? TryBuild(PricingService service)
        {
            if (service == null) throw new ArgumentNullException(nameof(service));
            try
            {
                return service.Effective();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ConfigFileJsonException)
            {
                return null;
            }
        }

        #endregion
    }
}
