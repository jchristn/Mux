namespace Test.Shared.Suites.Spend
{
    using System;
    using System.Text.Json;
    using System.Threading;
    using Mux.Core.Agent;
    using Mux.Core.Llm;
    using Mux.Core.Models;
    using Mux.Core.Settings;
    using Mux.Core.Telemetry;
    using Mux.Server.Administration;
    using Test.Shared.Suites.Routing;
    using Test.Shared.Support;

    /// <summary>
    /// Cases for <see cref="SpendCapGuard"/> and the <c>limits</c> settings: caps, per-model pricing, unpriced models,
    /// formatting, normalization, and the settings catalog.
    /// </summary>
    public static class SpendGuardCases
    {
        #region Public-Methods

        /// <summary>Registers the cases.</summary>
        /// <param name="add">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Action> add)
        {
            add("RunCapStopsAtTheCap", "The run cap allows calls below it and stops once the run's spend reaches it", () =>
            {
                SpendCapGuard guard = new SpendCapGuard(new LimitsSettings { MaxRunUsd = 1 }, null, RoutingTestSupport.Pricing());
                MuxAssert.IsNull(guard.CheckBeforeCall(), "nothing spent");
                SpendStatusEvent? status = guard.RecordCall(RoutingTestSupport.BigModel, Usage(50000));
                MuxAssert.IsNotNull(status, "status when a cap is set");
                MuxAssert.AreEqual(0.5, status!.RunUsd, "half a dollar");
                MuxAssert.AreEqual(1.0, status.MaxRunUsd, "cap echoed");
                MuxAssert.IsNull(guard.CheckBeforeCall(), "below the cap");
                guard.RecordCall(RoutingTestSupport.BigModel, Usage(50000));
                string? stop = guard.CheckBeforeCall();
                MuxAssert.Contains("per-run spend cap of $1.00", stop, "stop names the cap");
                MuxAssert.Contains("limits.maxRunUsd", stop, "stop names the setting");
            });
            add("DailyCapCountsEarlierSpend", "The daily cap counts earlier spend today plus this run", () =>
            {
                SpendCapGuard guard = new SpendCapGuard(new LimitsSettings { MaxDailyUsd = 5 }, new FixedDailySpendSource(4.9), RoutingTestSupport.Pricing());
                guard.InitializeAsync(CancellationToken.None).GetAwaiter().GetResult();
                MuxAssert.AreEqual(4.9, guard.TodayUsd, "earlier spend");
                MuxAssert.IsNull(guard.CheckBeforeCall(), "below");
                guard.RecordCall(RoutingTestSupport.BigModel, Usage(10000));
                MuxAssert.Contains("daily spend cap of $5.00", guard.CheckBeforeCall(), "reached");
                guard.InitializeAsync(CancellationToken.None).GetAwaiter().GetResult();
                MuxAssert.IsTrue(Math.Abs(guard.TodayUsd - 5.0) < 1e-9, "a second initialize reads nothing again");
            });
            add("PricedPerModel", "Each call is priced with the model that answered", () =>
            {
                SpendCapGuard guard = new SpendCapGuard(new LimitsSettings { MaxRunUsd = 100 }, null, RoutingTestSupport.Pricing());
                guard.RecordCall(RoutingTestSupport.BigModel, Usage(1000000));
                guard.RecordCall(RoutingTestSupport.CheapModel, Usage(1000000));
                MuxAssert.AreEqual(11.0, guard.RunUsd, "$10 + $1");
            });
            add("UnpricedCountsZeroAndWarnsOnce", "A model with no price counts as $0 and is reported once", () =>
            {
                SpendCapGuard guard = new SpendCapGuard(new LimitsSettings { MaxRunUsd = 1 }, null, RoutingTestSupport.Pricing());
                SpendStatusEvent? first = guard.RecordCall("mystery-model", Usage(9000000));
                MuxAssert.AreEqual("mystery-model", first!.UnpricedModel, "reported");
                MuxAssert.AreEqual(0.0, guard.RunUsd, "counted as $0");
                MuxAssert.IsTrue(guard.HadUnpricedCall, "flag");
                MuxAssert.IsNull(guard.RecordCall("mystery-model", Usage(1))!.UnpricedModel, "only once");
                MuxAssert.IsNull(guard.CheckBeforeCall(), "never stops on unpriced calls");
            });
            add("UnpricedWithoutCapsIsSilent", "Without caps an unpriced model raises no warning, since nothing is capped", () =>
            {
                SpendCapGuard guard = new SpendCapGuard(new LimitsSettings(), null, RoutingTestSupport.Pricing());
                MuxAssert.IsNull(guard.RecordCall("mystery-model", Usage(1000)), "no event");
                MuxAssert.IsFalse(guard.HadUnpricedCall, "not flagged");
            });
            add("NoCapsNoEvents", "With no caps and every model priced the guard emits nothing and never stops", () =>
            {
                SpendCapGuard guard = new SpendCapGuard(null, null, RoutingTestSupport.Pricing());
                MuxAssert.IsFalse(guard.Enabled, "off");
                MuxAssert.IsNull(guard.RecordCall(RoutingTestSupport.BigModel, Usage(99999999)), "no status");
                MuxAssert.IsNull(guard.CheckBeforeCall(), "no stop");
                SpendCapGuard unpricedTable = new SpendCapGuard(new LimitsSettings { MaxRunUsd = 1 }, null, null);
                MuxAssert.IsNull(unpricedTable.RecordCall("x", Usage(5))!.UnpricedModel, "no pricing table means no unpriced warning");
                MuxAssert.IsNull(new SpendCapGuard(null, null, RoutingTestSupport.Pricing()).RecordCall("x", null), "no usage, nothing");
            });
            add("UsdFormat", "Amounts show cents, and fractions of a cent keep four places", () =>
            {
                MuxAssert.AreEqual("$1.25", SpendCapGuard.Usd(1.25), "cents");
                MuxAssert.AreEqual("$0.0042", SpendCapGuard.Usd(0.0042), "fraction of a cent");
                MuxAssert.AreEqual("$0.00", SpendCapGuard.Usd(0), "zero");
            });
            add("LimitsNormalize", "limits treat null, zero, negative, NaN, and infinity as off and round-trip through JSON", () =>
            {
                LimitsSettings limits = new LimitsSettings { MaxRunUsd = -1, MaxDailyUsd = double.NaN };
                MuxAssert.IsNull(limits.MaxRunUsd, "negative off");
                MuxAssert.IsNull(limits.MaxDailyUsd, "NaN off");
                limits.MaxRunUsd = double.PositiveInfinity;
                MuxAssert.IsNull(limits.MaxRunUsd, "infinity off");
                limits.MaxRunUsd = 0;
                MuxAssert.IsNull(limits.MaxRunUsd, "zero off");
                MuxAssert.IsFalse(limits.Enabled, "disabled");
                MuxSettings settings = JsonSerializer.Deserialize<MuxSettings>("{\"limits\":{\"maxRunUsd\":2.5,\"maxDailyUsd\":20}}")!;
                MuxAssert.AreEqual(2.5, settings.Limits.MaxRunUsd, "run cap read");
                MuxAssert.AreEqual(20.0, settings.Limits.MaxDailyUsd, "daily cap read");
                MuxAssert.IsTrue(settings.Limits.Enabled, "enabled");
                MuxAssert.Contains("\"maxRunUsd\":2.5", JsonSerializer.Serialize(settings), "written");
                MuxAssert.IsNull(new MuxSettings().Limits.MaxRunUsd, "off by default");
                settings.Limits = null!;
                MuxAssert.IsNotNull(settings.Limits, "never null");
            });
            add("NormalizerCopiesLimits", "SettingsNormalizer keeps the limits group", () =>
            {
                MuxSettings settings = new MuxSettings();
                settings.Limits.MaxDailyUsd = 7;
                MuxSettings normalized = SettingsNormalizer.Normalize(settings);
                MuxAssert.AreEqual(7.0, normalized.Limits.MaxDailyUsd, "copied");
                MuxAssert.IsFalse(ReferenceEquals(settings.Limits, normalized.Limits), "a copy");
            });
            add("SettingsCatalogFields", "limits.maxRunUsd and limits.maxDailyUsd are dashboard and REST settings fields where 0 means off", () =>
            {
                System.Collections.Generic.Dictionary<string, SettingsField> fields = new System.Collections.Generic.Dictionary<string, SettingsField>();
                foreach (SettingsField field in SettingsCatalog.All) fields[field.Path] = field;
                MuxAssert.IsTrue(fields.ContainsKey("limits.maxRunUsd"), "run cap field");
                MuxAssert.IsTrue(fields.ContainsKey("limits.maxDailyUsd"), "daily cap field");
                MuxSettings settings = new MuxSettings();
                fields["limits.maxRunUsd"].Write(settings, 3.5);
                MuxAssert.AreEqual(3.5, settings.Limits.MaxRunUsd, "written");
                fields["limits.maxRunUsd"].Write(settings, 0);
                MuxAssert.IsNull(settings.Limits.MaxRunUsd, "0 turns it off");
                MuxAssert.AreEqual(0.0, Convert.ToDouble(fields["limits.maxDailyUsd"].Read(settings), System.Globalization.CultureInfo.InvariantCulture), "off reads 0");
            });
        }

        #endregion

        #region Private-Methods

        private static LlmUsage Usage(int inputTokens)
        {
            return new LlmUsage { InputTokens = inputTokens, TotalTokens = inputTokens };
        }

        #endregion
    }
}
