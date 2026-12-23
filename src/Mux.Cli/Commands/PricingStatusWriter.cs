namespace Mux.Cli.Commands
{
    using System;
    using System.Globalization;
    using System.IO;
    using Mux.Core.Pricing;
    using Mux.Core.Telemetry;
    using Mux.Localization;

    /// <summary>
    /// Writes pricing source status, refresh outcomes, and model prices as localized text lines, shared by
    /// <c>mux pricing</c> and the terminal's <c>/pricing</c>.
    /// <para>Thread safety: stateless; safe for concurrent use.</para>
    /// </summary>
    public static class PricingStatusWriter
    {
        #region Public-Methods

        /// <summary>
        /// Write the status of the configured pricing source.
        /// </summary>
        /// <param name="status">The status.</param>
        /// <param name="output">Where to write.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static void WriteStatus(PricingSourceStatus status, TextWriter output)
        {
            if (status == null) throw new ArgumentNullException(nameof(status));
            if (output == null) throw new ArgumentNullException(nameof(output));
            output.WriteLine(status.Known
                ? Loc.T("cli.pricing.source", status.Source, status.DisplayName)
                : Loc.T("cli.pricing.sourceUnknown", status.Source));
            output.WriteLine(Loc.T("cli.pricing.models", status.ModelCount, status.ProviderModelCount, status.OverrideCount));
            if (status.Remote)
            {
                output.WriteLine(status.FetchedUtc == null
                    ? Loc.T("cli.pricing.neverFetched")
                    : Loc.T("cli.pricing.fetched", status.FetchedUtc.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), (status.AgeHours ?? 0).ToString("0.#", CultureInfo.CurrentCulture)));
                if (status.Stale) output.WriteLine(Loc.T("cli.pricing.stale"));
                if (!String.IsNullOrWhiteSpace(status.LastError)) output.WriteLine(Loc.T("cli.pricing.lastError", status.LastError));
                if (status.FallbackProviders.Count > 0) output.WriteLine(Loc.T("cli.pricing.fallback", String.Join(", ", status.FallbackProviders)));
            }

            foreach (string notice in status.Notices)
            {
                output.WriteLine(Loc.T("cli.pricing.notice", notice));
            }
        }

        /// <summary>
        /// Write a refresh outcome.
        /// </summary>
        /// <param name="result">The outcome.</param>
        /// <param name="output">Where to write.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static void WriteRefresh(PricingRefreshResult result, TextWriter output)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (output == null) throw new ArgumentNullException(nameof(output));
            if (result.Skipped) output.WriteLine(Loc.T("cli.pricing.refreshSkipped", result.Source));
            else if (result.Success) output.WriteLine(Loc.T("cli.pricing.refreshOk", result.Source, result.ModelCount));
            else output.WriteLine(Loc.T("cli.pricing.refreshFailed", result.ErrorCode ?? "error", result.Message));
            foreach (string warning in result.Warnings)
            {
                output.WriteLine(Loc.T("cli.pricing.warning", warning));
            }
        }

        /// <summary>
        /// Write one model's price and origin.
        /// </summary>
        /// <param name="info">The model's price.</param>
        /// <param name="output">Where to write.</param>
        /// <param name="detail">Whether to add the upstream provider, match, and notes.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static void WriteModel(PricingModelInfo info, TextWriter output, bool detail)
        {
            if (info == null) throw new ArgumentNullException(nameof(info));
            if (output == null) throw new ArgumentNullException(nameof(output));
            if (info.Pricing == null)
            {
                output.WriteLine(Loc.T("cli.pricing.unpriced", info.Model));
                return;
            }

            ModelPricing p = info.Pricing;
            output.WriteLine(Loc.T("cli.pricing.modelLine", info.Model, Money(p.InputPerMTok), Money(p.CachedInputPerMTok), Money(p.OutputPerMTok), Loc.T("pricing.origin." + (info.Origin ?? "file"))));
            if (!detail) return;
            if (!String.IsNullOrWhiteSpace(info.MatchedModel) && !String.Equals(info.MatchedModel, info.Model, StringComparison.OrdinalIgnoreCase)) output.WriteLine(Loc.T("cli.pricing.matched", info.MatchedModel));
            if (!String.IsNullOrWhiteSpace(info.Upstream)) output.WriteLine(Loc.T("cli.pricing.upstream", info.Upstream));
            foreach (string note in info.Notes)
            {
                output.WriteLine(Loc.T("cli.pricing.notice", note));
            }
        }

        /// <summary>
        /// Format a US-dollar rate with up to four decimals, in the invariant culture so it reads the same in every locale.
        /// </summary>
        /// <param name="value">The rate.</param>
        /// <returns>The formatted rate.</returns>
        public static string Money(double value)
        {
            return value.ToString("0.00##", CultureInfo.InvariantCulture);
        }

        #endregion
    }
}
