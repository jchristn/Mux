namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Diagnostics.Metrics;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Runtime.CompilerServices;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Observability;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Cardinality guard for every instrument on the <c>Mux</c> meter (ENDPOINT_SYNC_PLAN.md P5.1, audit row TEL-3):
    /// every recording helper is driven once, then every instrument published on the meter must have been measured,
    /// every tag key must be on the allowlist, every tag value must be a short bounded code (no ids, names, paths, URLs,
    /// or secrets), and every histogram must have a bucket group. A new instrument or label key fails here until it is
    /// added to the allowlist on purpose.
    /// </summary>
    public static class TelemetryLabelsSuite
    {
        private const string Suite = "TelemetryLabels";

        private static readonly HashSet<string> _AllowedKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            MuxTelemetryNames.LabelOutcome, MuxTelemetryNames.LabelCallKind, MuxTelemetryNames.LabelStage, MuxTelemetryNames.LabelErrorType,
            MuxTelemetryNames.LabelStrategy, MuxTelemetryNames.LabelToolKind, MuxTelemetryNames.LabelToolName, MuxTelemetryNames.LabelDecision,
            MuxTelemetryNames.LabelProvider, MuxTelemetryNames.LabelLlmOperation, MuxTelemetryNames.LabelTokenType, MuxTelemetryNames.LabelService,
            MuxTelemetryNames.LabelOperation, MuxTelemetryNames.LabelStatus, MuxTelemetryNames.LabelVersion, MuxTelemetryNames.LabelRuntime,
            MuxTelemetryNames.LabelReason, MuxTelemetryNames.LabelState, MuxTelemetryNames.LabelKind, MuxTelemetryNames.LabelScheme,
            MuxTelemetryNames.LabelResult, MuxTelemetryNames.LabelTool, MuxTelemetryNames.LabelTransport, MuxTelemetryNames.LabelFile
        };

        // Build info carries the product version and runtime description; every other value is a bounded code.
        private static readonly HashSet<string> _FreeTextKeys = new HashSet<string>(StringComparer.Ordinal) { MuxTelemetryNames.LabelVersion, MuxTelemetryNames.LabelRuntime };

        private static readonly Regex _BoundedValue = new Regex("^[a-z0-9_./-]{1,48}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Type[] _TelemetryTypes = new Type[]
        {
            typeof(MuxTelemetry), typeof(MuxCloudTelemetry), typeof(MuxAuthTelemetry), typeof(MuxMcpServerTelemetry), typeof(MuxConfigTelemetry)
        };

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(Suite, "Every Mux instrument has allowlisted, bounded labels", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(Suite, "EveryInstrumentLabelAllowlisted", "Every instrument on the Mux meter is measured and uses only allowlisted, bounded tag keys and values", EveryInstrumentLabelAllowlistedAsync),
                new TestCaseDescriptor(Suite, "HistogramsHaveBuckets", "Every Mux histogram is in exactly one bucket group and is measured in seconds", HistogramsHaveBucketsAsync),
                new TestCaseDescriptor(Suite, "DashboardsUseKnownMetrics", "Every mux_ series a Grafana dashboard queries is a Prometheus name of an instrument on the Mux meter", DashboardsUseKnownMetricsAsync)
            });
        }

        #region Cases

        private static Task EveryInstrumentLabelAllowlistedAsync(CancellationToken ct)
        {
            foreach (Type type in _TelemetryTypes) RuntimeHelpers.RunClassConstructor(type.TypeHandle);
            ConcurrentDictionary<string, Instrument> published = new ConcurrentDictionary<string, Instrument>(StringComparer.Ordinal);
            ConcurrentDictionary<string, ConcurrentBag<string>> seen = new ConcurrentDictionary<string, ConcurrentBag<string>>(StringComparer.Ordinal);
            using (MeterListener listener = new MeterListener())
            {
                listener.InstrumentPublished = (Instrument instrument, MeterListener l) =>
                {
                    if (instrument.Meter.Name != MuxTelemetryNames.MeterName) return;
                    published[instrument.Name] = instrument;
                    l.EnableMeasurementEvents(instrument);
                };
                listener.SetMeasurementEventCallback<long>((Instrument i, long v, ReadOnlySpan<KeyValuePair<string, object?>> t, object? s) => Observe(seen, i, t));
                listener.SetMeasurementEventCallback<int>((Instrument i, int v, ReadOnlySpan<KeyValuePair<string, object?>> t, object? s) => Observe(seen, i, t));
                listener.SetMeasurementEventCallback<double>((Instrument i, double v, ReadOnlySpan<KeyValuePair<string, object?>> t, object? s) => Observe(seen, i, t));
                listener.Start();
                foreach (Type type in _TelemetryTypes) DriveRecorders(type);
                listener.RecordObservableInstruments();
            }

            MuxAssert.IsTrue(published.Count >= 50, "instruments published on the Mux meter (" + published.Count + ")");
            List<string> unmeasured = published.Values
                .Where((Instrument i) => !i.IsObservable && !seen.ContainsKey(i.Name))
                .Select((Instrument i) => i.Name)
                .OrderBy((string n) => n, StringComparer.Ordinal)
                .ToList();
            MuxAssert.IsTrue(unmeasured.Count == 0, "instruments with no recording helper exercised here: " + string.Join(", ", unmeasured));
            MuxAssert.IsTrue(seen.ContainsKey(MuxTelemetryNames.CloudTunnelState), "the tunnel state gauge always reports");

            List<string> problems = new List<string>();
            foreach (KeyValuePair<string, ConcurrentBag<string>> instrument in seen)
            {
                foreach (string pair in instrument.Value.Distinct(StringComparer.Ordinal))
                {
                    int split = pair.IndexOf('=');
                    string key = pair.Substring(0, split);
                    string value = pair.Substring(split + 1);
                    if (!_AllowedKeys.Contains(key)) problems.Add(instrument.Key + ": tag key '" + key + "' is not allowlisted");
                    else if (!_FreeTextKeys.Contains(key) && !_BoundedValue.IsMatch(value)) problems.Add(instrument.Key + ": " + key + "='" + value + "' is not a bounded code");
                }
            }

            MuxAssert.IsTrue(problems.Count == 0, string.Join("; ", problems));
            return Task.CompletedTask;
        }

        private static Task HistogramsHaveBucketsAsync(CancellationToken ct)
        {
            foreach (Type type in _TelemetryTypes) RuntimeHelpers.RunClassConstructor(type.TypeHandle);
            List<Instrument> histograms = new List<Instrument>();
            using (MeterListener listener = new MeterListener())
            {
                listener.InstrumentPublished = (Instrument instrument, MeterListener l) =>
                {
                    if (instrument.Meter.Name == MuxTelemetryNames.MeterName && instrument.GetType().IsGenericType && instrument.GetType().GetGenericTypeDefinition() == typeof(Histogram<>))
                    {
                        lock (histograms) histograms.Add(instrument);
                    }
                };
                listener.Start();
            }

            HashSet<string> longNames = new HashSet<string>(MuxTelemetry.LongHistogramNames, StringComparer.Ordinal);
            HashSet<string> shortNames = new HashSet<string>(MuxTelemetry.ShortHistogramNames, StringComparer.Ordinal);
            List<string> problems = new List<string>();
            foreach (Instrument histogram in histograms)
            {
                bool inLong = longNames.Contains(histogram.Name);
                bool inShort = shortNames.Contains(histogram.Name);
                if (histogram.Name == MuxTelemetryNames.AgentIterations) continue;
                if (inLong == inShort) problems.Add(histogram.Name + " must be in exactly one bucket group");
                if (histogram.Unit != "s") problems.Add(histogram.Name + " unit is '" + histogram.Unit + "', not seconds");
            }

            MuxAssert.IsTrue(histograms.Count >= 15, "histograms found (" + histograms.Count + ")");
            MuxAssert.IsTrue(problems.Count == 0, string.Join("; ", problems));
            return Task.CompletedTask;
        }

        private static Task DashboardsUseKnownMetricsAsync(CancellationToken ct)
        {
            foreach (Type type in _TelemetryTypes) RuntimeHelpers.RunClassConstructor(type.TypeHandle);
            HashSet<string> known = new HashSet<string>(StringComparer.Ordinal);
            using (MeterListener listener = new MeterListener())
            {
                listener.InstrumentPublished = (Instrument instrument, MeterListener l) =>
                {
                    if (instrument.Meter.Name != MuxTelemetryNames.MeterName) return;
                    lock (known)
                    {
                        foreach (string name in PrometheusNames(instrument)) known.Add(name);
                    }
                };
                listener.Start();
            }

            string folder = RepositoryRoot.Combine("assets/grafana");
            List<string> files = Directory.GetFiles(folder, "mux-*.json").OrderBy((string f) => f, StringComparer.Ordinal).ToList();
            MuxAssert.IsTrue(files.Any((string f) => Path.GetFileName(f) == "mux-cloud.json"), "mux-cloud.json is shipped");
            List<string> unknown = new List<string>();
            foreach (string file in files)
            {
                using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file)))
                {
                    foreach (string expr in Expressions(doc.RootElement))
                    {
                        string unquoted = Regex.Replace(expr, "\"[^\"]*\"", "\"\"");
                        foreach (Match match in Regex.Matches(unquoted, "\\bmux_[a-z0-9_]+"))
                        {
                            if (!known.Contains(match.Value)) unknown.Add(Path.GetFileName(file) + ": " + match.Value);
                        }
                    }
                }
            }

            MuxAssert.IsTrue(unknown.Count == 0, "dashboard series with no instrument: " + string.Join(", ", unknown.Distinct(StringComparer.Ordinal)));
            return Task.CompletedTask;
        }

        #endregion

        #region Helpers

        // The series a Prometheus exporter writes for an instrument: dots become underscores, "s" adds _seconds, counters
        // add _total, histograms add _bucket, _count, and _sum. Bracketed units ({run}) add nothing.
        private static IEnumerable<string> PrometheusNames(Instrument instrument)
        {
            string name = instrument.Name.Replace('.', '_');
            if (instrument.Unit == "s") name += "_seconds";
            Type type = instrument.GetType();
            Type? definition = type.IsGenericType ? type.GetGenericTypeDefinition() : null;
            if (definition == typeof(Counter<>) || definition == typeof(ObservableCounter<>)) return new string[] { name + "_total" };
            if (definition == typeof(Histogram<>)) return new string[] { name + "_bucket", name + "_count", name + "_sum" };
            return new string[] { name };
        }

        private static IEnumerable<string> Expressions(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if ((property.Name == "expr" || property.Name == "query" || property.Name == "definition") && property.Value.ValueKind == JsonValueKind.String)
                    {
                        yield return property.Value.GetString() ?? string.Empty;
                        continue;
                    }

                    foreach (string nested in Expressions(property.Value)) yield return nested;
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in element.EnumerateArray())
                {
                    foreach (string nested in Expressions(item)) yield return nested;
                }
            }
        }

        private static void Observe(ConcurrentDictionary<string, ConcurrentBag<string>> seen, Instrument instrument, ReadOnlySpan<KeyValuePair<string, object?>> tags)
        {
            ConcurrentBag<string> pairs = seen.GetOrAdd(instrument.Name, (string _) => new ConcurrentBag<string>());
            foreach (KeyValuePair<string, object?> tag in tags) pairs.Add(tag.Key + "=" + (tag.Value?.ToString() ?? string.Empty));
        }

        // Calls every public static recording helper (Record*, Add*, AgentRunStarted) once with sample arguments. A helper
        // taking a single int delta is called with +1 then -1 so process-wide up/down counters end where they began.
        private static void DriveRecorders(Type type)
        {
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                if (method.ReturnType != typeof(void)) continue;
                if (!method.Name.StartsWith("Record", StringComparison.Ordinal) && !method.Name.StartsWith("Add", StringComparison.Ordinal) && method.Name != "AgentRunStarted") continue;
                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length == 1 && parameters[0].ParameterType == typeof(int))
                {
                    method.Invoke(null, new object?[] { 1 });
                    method.Invoke(null, new object?[] { -1 });
                    continue;
                }

                object?[] args = parameters.Select((ParameterInfo p) => Sample(p)).ToArray();
                method.Invoke(null, args);
            }
        }

        private static object? Sample(ParameterInfo parameter)
        {
            Type type = parameter.ParameterType;
            if (type == typeof(string)) return "success";
            if (type == typeof(double)) return 0.25;
            if (type == typeof(int)) return 1;
            if (type == typeof(long)) return parameter.Name != null && parameter.Name.EndsWith("Timestamp", StringComparison.Ordinal) ? Stopwatch.GetTimestamp() : 1L;
            if (type == typeof(bool)) return true;
            if (type == typeof(Exception)) return new IOException("sample");
            if (type.IsEnum) return Enum.GetValues(type).GetValue(0);
            return null;
        }

        #endregion
    }
}
