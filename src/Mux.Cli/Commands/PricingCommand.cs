namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Pricing;
    using Mux.Core.Settings;
    using Mux.Localization;

    /// <summary>
    /// Implements <c>mux pricing</c>: where usage cost comes from. <c>status</c> (the default) shows the configured source
    /// and how fresh its prices are; <c>source [&lt;name&gt;]</c> shows or switches it (and refreshes a remote source unless
    /// <c>--no-refresh</c>); <c>refresh</c> fetches prices now; <c>show [&lt;model&gt;]</c> explains one model's price or lists
    /// every price with its origin; <c>providers</c> lists the registered providers; <c>estimate</c> prices usage exactly
    /// with a provider that supports it. Every action takes <c>--output-format json</c>.
    /// </summary>
    public sealed class PricingCommand
    {
        #region Private-Members

        private readonly PricingService _Service;
        private readonly TextWriter _Out;
        private readonly TextWriter _Err;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="PricingCommand"/> class.
        /// </summary>
        /// <param name="service">The pricing service, or null for one over the active configuration directory.</param>
        /// <param name="output">Standard output, or null for the console.</param>
        /// <param name="error">Standard error, or null for the console.</param>
        public PricingCommand(PricingService? service = null, TextWriter? output = null, TextWriter? error = null)
        {
            _Service = service ?? new PricingService();
            _Out = output ?? Console.Out;
            _Err = error ?? Console.Error;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Runs the verb.
        /// </summary>
        /// <param name="args">Arguments after <c>pricing</c>.</param>
        /// <param name="token">Cancels a refresh or estimate.</param>
        /// <returns>0 on success, 1 when a refresh or estimate failed, 2 on bad usage.</returns>
        public async Task<int> RunAsync(string[] args, CancellationToken token)
        {
            PricingArguments parsed = PricingArguments.Parse(args ?? Array.Empty<string>());
            if (parsed.Error != null)
            {
                _Err.WriteLine(Loc.T("cli.pricing.unknownOption", parsed.Error, Loc.T("cli.pricing.usage")));
                return 2;
            }

            try
            {
                switch (parsed.Action)
                {
                    case "status":
                        return Status(parsed.Json);
                    case "source":
                        return await SourceAsync(parsed, token).ConfigureAwait(false);
                    case "refresh":
                        return await RefreshAsync(parsed.Json, token).ConfigureAwait(false);
                    case "show":
                        return Show(parsed);
                    case "providers":
                        return Providers(parsed.Json);
                    case "estimate":
                        return await EstimateAsync(parsed, token).ConfigureAwait(false);
                    default:
                        _Err.WriteLine(Loc.T("cli.pricing.usage"));
                        return 2;
                }
            }
            catch (Exception ex) when (ex is PricingProviderException || ex is NotSupportedException || ex is ConfigFileJsonException || ex is IOException)
            {
                if (parsed.Json)
                {
                    _Out.WriteLine(StructuredOutputFormatter.FormatObject(new { success = false, error = ex.Message, errorCode = (ex as PricingProviderException)?.Code }));
                }
                else
                {
                    _Err.WriteLine(ex.Message);
                }

                return 1;
            }
        }

        #endregion

        #region Private-Methods

        private int Status(bool json)
        {
            PricingSourceStatus status = _Service.GetStatus();
            if (json) _Out.WriteLine(StructuredOutputFormatter.FormatObject(status));
            else PricingStatusWriter.WriteStatus(status, _Out);
            return 0;
        }

        private async Task<int> SourceAsync(PricingArguments parsed, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(parsed.Target)) return Status(parsed.Json);
            if (_Service.Registry.Find(parsed.Target) == null)
            {
                string message = Loc.T("cli.pricing.unknownSource", parsed.Target, String.Join(", ", _Service.Registry.Names));
                if (parsed.Json) _Out.WriteLine(StructuredOutputFormatter.FormatObject(new { success = false, error = message, errorCode = "unknown_source" }));
                else _Err.WriteLine(message);
                return 2;
            }

            PricingRefreshResult? refresh = await _Service.SetSourceAsync(parsed.Target, !parsed.NoRefresh, token).ConfigureAwait(false);
            PricingSourceStatus status = _Service.GetStatus();
            if (parsed.Json)
            {
                _Out.WriteLine(StructuredOutputFormatter.FormatObject(new { success = refresh == null || refresh.Success, status, refresh }));
            }
            else
            {
                _Out.WriteLine(Loc.T("cli.pricing.switched", status.Source));
                if (refresh != null) PricingStatusWriter.WriteRefresh(refresh, _Out);
                PricingStatusWriter.WriteStatus(status, _Out);
            }

            return refresh == null || refresh.Success ? 0 : 1;
        }

        private async Task<int> RefreshAsync(bool json, CancellationToken token)
        {
            PricingRefreshResult result = await _Service.RefreshAsync(token).ConfigureAwait(false);
            if (json) _Out.WriteLine(StructuredOutputFormatter.FormatObject(result));
            else PricingStatusWriter.WriteRefresh(result, _Out);
            return result.Success ? 0 : 1;
        }

        private int Show(PricingArguments parsed)
        {
            string? upstream = PricingAdapterMap.UpstreamFor(parsed.Adapter);
            if (!String.IsNullOrWhiteSpace(parsed.Target))
            {
                PricingModelInfo info = _Service.Describe(parsed.Target, upstream);
                if (parsed.Json) _Out.WriteLine(StructuredOutputFormatter.FormatObject(new { success = info.Pricing != null, model = info }));
                else PricingStatusWriter.WriteModel(info, _Out, detail: true);
                return info.Pricing != null ? 0 : 1;
            }

            List<PricingModelInfo> all = _Service.DescribeAll();
            if (parsed.Json)
            {
                _Out.WriteLine(StructuredOutputFormatter.FormatObject(new { success = true, count = all.Count, models = all }));
                return 0;
            }

            foreach (PricingModelInfo info in all)
            {
                PricingStatusWriter.WriteModel(info, _Out, detail: false);
            }

            return 0;
        }

        private int Providers(bool json)
        {
            List<PricingProviderSummary> providers = _Service.ListProviders();
            if (json)
            {
                _Out.WriteLine(StructuredOutputFormatter.FormatObject(new { success = true, providers }));
                return 0;
            }

            foreach (PricingProviderSummary provider in providers)
            {
                _Out.WriteLine(Loc.T(provider.Active ? "cli.pricing.providerActive" : "cli.pricing.providerLine", provider.Name, provider.Description));
            }

            return 0;
        }

        private async Task<int> EstimateAsync(PricingArguments parsed, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(parsed.Model) || String.IsNullOrWhiteSpace(parsed.Provider))
            {
                _Err.WriteLine(Loc.T("cli.pricing.usage"));
                return 2;
            }

            PricingEstimateItem item = new PricingEstimateItem
            {
                Id = "1",
                Provider = parsed.Provider,
                Model = parsed.Model,
                TimestampUtc = parsed.Date,
                InputTokens = parsed.InputTokens,
                CacheReadTokens = parsed.CachedTokens,
                CacheWriteTokens = parsed.CacheWriteTokens,
                OutputTokens = parsed.OutputTokens
            };
            PricingEstimateResult result = await _Service.EstimateAsync(new List<PricingEstimateItem> { item }, token).ConfigureAwait(false);
            bool priced = result.Items.Count > 0 && result.Items[0].Error == null;
            if (parsed.Json)
            {
                _Out.WriteLine(StructuredOutputFormatter.FormatObject(new { success = priced, estimate = result }));
                return priced ? 0 : 1;
            }

            foreach (PricingEstimateItemResult line in result.Items)
            {
                if (line.Error != null)
                {
                    _Out.WriteLine(Loc.T("cli.pricing.estimateError", parsed.Model, line.Error));
                    continue;
                }

                _Out.WriteLine(Loc.T("cli.pricing.estimateTotal", (line.TotalUsd ?? 0m).ToString("0.######", CultureInfo.InvariantCulture), line.MatchedModel ?? parsed.Model));
                if (line.Unpriced.Count > 0) _Out.WriteLine(Loc.T("cli.pricing.estimateUnpriced", String.Join(", ", line.Unpriced)));
                foreach (string warning in line.Warnings)
                {
                    _Out.WriteLine(Loc.T("cli.pricing.warning", warning));
                }
            }

            return priced ? 0 : 1;
        }

        #endregion
    }
}
