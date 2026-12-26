namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Core.Telemetry;
    using Touchstone.Core;
    using TUIKit;
    using TUIKit.Input;
    using static Test.Shared.Support.UsageChartsFixture;
    using static Test.Shared.Support.UsageChartsScreen;

    /// <summary>
    /// Touchstone suite for the charts of <see cref="UsageChartsModal"/> other than the heatmap: calls with failure reasons,
    /// tokens by type, the metric by dimension, cost, the four box plots, usage by dimension, the metric picker, and the
    /// lines mode.
    /// </summary>
    public static class UsageChartsModalPagesSuite
    {
        private const string SuiteId = "UsageChartsModalPages";

        /// <summary>
        /// Builds the usage-charts-modal pages suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the usage-charts-modal pages cases.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "Usage charts modal: stacked, line, box plot, and usage-by charts",
                new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(SuiteId, "CallsPageSucceededFailedAndReasons", "Calls stack succeeded (green) and failed (red) with a failure-reasons list, or a no-failures note", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = NewModal();
                        CellBuffer buffer = RenderBuffer(modal, 120, 40);
                        string text = Flatten(buffer);
                        MuxAssert.Contains("Calls ↑", text, "calls axis");
                        MuxAssert.Contains("succeeded", text, "succeeded legend");
                        MuxAssert.Contains("failed", text, "failed legend");
                        MuxAssert.Contains("Failure reasons", text, "reasons heading");
                        MuxAssert.Contains("rate_limited", text, "most frequent reason");
                        MuxAssert.Contains("timeout", text, "second reason");
                        MuxAssert.IsTrue(text.IndexOf("rate_limited", StringComparison.Ordinal) < text.IndexOf("timeout", StringComparison.Ordinal), "most frequent first");
                        MuxAssert.Contains("14", text, "Y axis max is the largest call count");
                        HashSet<Color> colors = BarColors(buffer);
                        MuxAssert.IsTrue(colors.Contains(Color.FromPalette(2)), "succeeded segment is green");
                        MuxAssert.IsTrue(colors.Contains(Color.FromPalette(1)), "failed segment is red");
                        MuxAssert.Contains("errors", text, "cursor detail shows the error rate");

                        UsageChartData clean = SampleData();
                        clean.ErrorCounts.Clear();
                        MuxAssert.Contains("No failures in this range.", Render(new UsageChartsModal("Usage", _ => clean, UsageRange.Day), 120, 40), "empty reasons");
                        MuxAssert.Contains("Failure reasons", Render(new UsageChartsModal("Usage", _ => SampleData(), UsageRange.Day), 60, 40), "narrow layout puts reasons under the chart");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "TokensByTypeStacks", "Tokens stack uncached input, cached input, and output in three colors on a total scale", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = NewModal();
                        modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        CellBuffer buffer = RenderBuffer(modal, 120, 40);
                        string text = Flatten(buffer);
                        MuxAssert.Contains("uncached input", text, "uncached legend");
                        MuxAssert.Contains("cached input", text, "cached legend");
                        MuxAssert.Contains("output", text, "output legend");
                        MuxAssert.Contains("9k", text, "Y axis max is the largest bucket total");
                        MuxAssert.AreEqual(3, BarColors(buffer).Count, "three token types");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "TokensByDimensionAndCycling", "Tokens by dimension stack top values plus grey Other, and d/D cycle the dimension for both dimension pages", (CancellationToken ct) =>
                    {
                        List<string> requested = new List<string>();
                        UsageChartsModal modal = new UsageChartsModal("Usage", _ => SampleData(), UsageRange.Day, (data, dim) => { requested.Add(dim); return DimensionData(dim); });
                        MuxAssert.AreEqual("model", modal.Dimension, "model is the default");
                        modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        CellBuffer buffer = RenderBuffer(modal, 120, 40);
                        string text = Flatten(buffer);
                        MuxAssert.Contains("Tokens by model", text, "title");
                        MuxAssert.Contains("model-a", text, "first series legend");
                        MuxAssert.Contains("model-b", text, "second series legend");
                        MuxAssert.Contains("Other", text, "other legend");
                        MuxAssert.Contains("d dimension", text, "footer advertises the dimension key");
                        HashSet<Color> colors = BarColors(buffer);
                        MuxAssert.IsTrue(colors.Contains(OtherGrey), "Other is grey");
                        MuxAssert.AreEqual(3, colors.Count, "one color per series");

                        string[] expected = { "endpoint", "provider", "callkind", "model" };
                        string[] titles = { "Tokens by endpoint", "Tokens by provider", "Tokens by call kind", "Tokens by model" };
                        for (int i = 0; i < expected.Length; i++)
                        {
                            modal.HandleKey(KeyEvent.Char('d'));
                            MuxAssert.AreEqual(expected[i], modal.Dimension, "cycle " + i);
                            MuxAssert.AreEqual(expected[i], requested[requested.Count - 1], "provider re-queried for " + expected[i]);
                            string page = Render(modal, 120, 40);
                            MuxAssert.Contains(titles[i], page, "title for " + expected[i]);
                            MuxAssert.Contains(expected[i] + "-a", page, "series for " + expected[i]);
                        }

                        modal.HandleKey(KeyEvent.Char('D'));
                        MuxAssert.AreEqual("callkind", modal.Dimension, "D cycles backwards");
                        for (int i = 0; i < 6; i++) modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        MuxAssert.Contains("Usage by call kind", Render(modal, 120, 40), "usage-by page shares the dimension");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "CostTotals", "Cost draws one total column per bucket on a dollar scale", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = NewModal();
                        for (int i = 0; i < 3; i++) modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        CellBuffer buffer = RenderBuffer(modal, 120, 40);
                        string text = Flatten(buffer);
                        MuxAssert.Contains("Cost (USD)", text, "unit");
                        MuxAssert.Contains("$0.90", text, "Y axis max");
                        MuxAssert.AreEqual(1, BarColors(buffer).Count, "totals, not stacked by model");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "BoxPlotsForTimings", "Latency, TTFT, streaming, and throughput draw wick, avg-p95 box, avg mark, and p99 tick with a key", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = NewModal();
                        for (int i = 0; i < 4; i++) modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        string[] captions = { "Total latency", "Time to first token", "Streaming time", "Throughput (tokens/s)" };
                        string[] maxima = { "11.5s", "2.3s", "9.2s", "57.6" };
                        for (int page = 0; page < 4; page++)
                        {
                            CellBuffer buffer = RenderBuffer(modal, 120, 40);
                            string text = Flatten(buffer);
                            MuxAssert.Contains(captions[page], text, "caption " + page);
                            MuxAssert.Contains(maxima[page], text, "Y axis reaches the largest max on page " + page);
                            MuxAssert.Contains("min–max", text, "key: wick");
                            MuxAssert.Contains("avg–p95", text, "key: box");
                            MuxAssert.Contains("p99", text, "key: p99");
                            MuxAssert.Contains("p95 ", text, "cursor detail lists percentiles");
                            int wick = 0, box = 0, avg = 0, tick = 0;
                            for (int y = 5; y < 34; y++)
                                for (int x = 13; x < 117; x++)
                                {
                                    string g = buffer.Get(x, y).Grapheme;
                                    if (g == "│") wick++;
                                    else if (g == "█") box++;
                                    else if (g == "━") avg++;
                                    else if (g == "┼") tick++;
                                }

                            MuxAssert.IsTrue(wick > 7, "wicks drawn on page " + page);
                            MuxAssert.IsTrue(box > 0, "boxes drawn on page " + page);
                            MuxAssert.IsTrue(avg >= 7, "avg marks drawn on page " + page);
                            MuxAssert.IsTrue(tick >= 7, "p99 ticks drawn on page " + page);
                            modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        }

                        UsageChartData noSamples = SampleData();
                        foreach (UsageMetrics m in noSamples.Buckets) m.TtftMsDist = new UsageDistribution();
                        UsageChartsModal empty = new UsageChartsModal("Usage", _ => noSamples, UsageRange.Day);
                        for (int i = 0; i < 5; i++) empty.HandleKey(KeyEvent.Special(KeyCode.Right));
                        MuxAssert.Contains("No timing samples in this range.", Render(empty, 120, 40), "calls without samples");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "UsageByDimensionBars", "Usage by dimension lists at most ten values with stacked token bars and tokens, cost, and calls", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = NewModal();
                        for (int i = 0; i < 8; i++) modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        CellBuffer buffer = RenderBuffer(modal, 120, 40);
                        string text = Flatten(buffer);
                        MuxAssert.Contains("Usage by model", text, "title");
                        MuxAssert.Contains("model-a", text, "top row");
                        MuxAssert.Contains("12k tok · $1.20 · 30 calls", text, "row label shows tokens, cost, and calls");
                        MuxAssert.Contains("uncached input", text, "bar key");
                        MuxAssert.AreEqual(3, BarColors(buffer).Count, "bars stack three token types");
                        MuxAssert.IsTrue(text.IndexOf("model-a", StringComparison.Ordinal) < text.IndexOf("model-b", StringComparison.Ordinal), "sorted by cost");

                        UsageChartsModal none = new UsageChartsModal("Usage", _ => SampleData(), UsageRange.Day, (d, dim) => new UsageDimensionData());
                        for (int i = 0; i < 8; i++) none.HandleKey(KeyEvent.Special(KeyCode.Right));
                        MuxAssert.Contains("No usage in this range.", Render(none, 120, 40), "empty breakdown");

                        UsageChartsModal failing = new UsageChartsModal("Usage", _ => SampleData(), UsageRange.Day, (d, dim) => throw new InvalidOperationException("split broke"));
                        for (int i = 0; i < 8; i++) failing.HandleKey(KeyEvent.Special(KeyCode.Right));
                        MuxAssert.Contains("split broke", Render(failing, 120, 40), "dimension errors surface");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "MetricPickerRetitlesAndRescales", "m/M cycle tokens, calls, and cost on the by-dimension page; the title, axis, and values follow", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = NewModal();
                        MuxAssert.AreEqual("tokens", modal.Metric, "tokens is the default");
                        MuxAssert.AreEqual("tokens,calls,cost", string.Join(",", UsageChartsModal.Metrics), "metric order");
                        modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        MuxAssert.Contains("m metric (Tokens)", Render(modal, 160, 40), "footer advertises the metric key");

                        modal.HandleKey(KeyEvent.Char('m'));
                        MuxAssert.AreEqual("calls", modal.Metric, "m advances");
                        string calls = Render(modal, 160, 40);
                        MuxAssert.Contains("Calls by model", calls, "title follows the metric");
                        MuxAssert.Contains("Calls ↑", calls, "axis follows the metric");
                        // The last bucket stacks 7 + 14 + 21 calls.
                        MuxAssert.Contains("42", calls, "Y axis max is the largest call stack");
                        MuxAssert.Contains("total 12 calls", calls, "detail line totals calls for the cursor bucket");

                        modal.HandleKey(KeyEvent.Char('d'));
                        MuxAssert.Contains("Calls by endpoint", Render(modal, 160, 40), "dimension keeps the metric");
                        modal.HandleKey(KeyEvent.Char('m'));
                        string cost = Render(modal, 160, 40);
                        MuxAssert.Contains("Cost by endpoint", cost, "cost title");
                        MuxAssert.Contains("Cost (USD) ↑", cost, "cost axis");
                        modal.HandleKey(KeyEvent.Char('M'));
                        MuxAssert.AreEqual("calls", modal.Metric, "M goes back");
                        modal.HandleKey(KeyEvent.Char('m'));
                        modal.HandleKey(KeyEvent.Char('m'));
                        MuxAssert.AreEqual("tokens", modal.Metric, "wraps to tokens");
                        MuxAssert.AreEqual("cost", new UsageChartsModal("Usage", _ => SampleData(), UsageRange.Day, initialMetric: "COST").Metric, "initial metric");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "UsageByRanksByMetric", "Usage by sorts its bars by the chosen metric and still labels tokens, cost, and calls", (CancellationToken ct) =>
                    {
                        UsageDimensionData Rows(string dimension)
                        {
                            UsageDimensionData data = DimensionData(dimension);
                            data.AllRows.AddRange(data.Rows);
                            data.AllRows.Add(new UsageBreakdownRow { Dimension = dimension, Value = "chatty", Metrics = new UsageMetrics { TotalTokens = 300, InputTokens = 200, OutputTokens = 100, CostUsd = 0.01, Calls = 90, Errors = 9 } });
                            return data;
                        }

                        UsageChartsModal modal = new UsageChartsModal("Usage", _ => SampleData(), UsageRange.Day, (d, dim) => Rows(dim));
                        for (int i = 0; i < 8; i++) modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        string tokens = Render(modal, 140, 40);
                        MuxAssert.Contains("sorted by tokens", tokens, "caption names the sort");
                        MuxAssert.IsTrue(tokens.IndexOf("model-a", StringComparison.Ordinal) < tokens.IndexOf("chatty", StringComparison.Ordinal), "tokens: chatty last");

                        modal.HandleKey(KeyEvent.Char('m'));
                        CellBuffer buffer = RenderBuffer(modal, 140, 40);
                        string calls = Flatten(buffer);
                        MuxAssert.Contains("Model ↓ · Calls → · sorted by calls", calls, "calls caption");
                        MuxAssert.IsTrue(calls.IndexOf("chatty", StringComparison.Ordinal) < calls.IndexOf("model-a", StringComparison.Ordinal), "calls: chatty first");
                        MuxAssert.Contains("90 calls", calls, "stats still list calls");
                        MuxAssert.Contains("tok", calls, "stats still list tokens");
                        MuxAssert.Contains("succeeded", calls, "calls legend");
                        HashSet<Color> colors = BarColors(buffer);
                        MuxAssert.AreEqual(2, colors.Count, "succeeded and failed bar parts");

                        modal.HandleKey(KeyEvent.Char('m'));
                        string cost = Render(modal, 140, 40);
                        MuxAssert.Contains("sorted by cost", cost, "cost caption");
                        MuxAssert.IsTrue(cost.IndexOf("model-a", StringComparison.Ordinal) < cost.IndexOf("chatty", StringComparison.Ordinal), "cost: chatty last");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "LinesModeDrawsBrailleLines", "l switches the stacked charts to unstacked braille lines with the same colors and legend; box plots stay boxes", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = NewModal();
                        MuxAssert.IsFalse(modal.Lines, "bars by default");
                        MuxAssert.Contains("l lines", Render(modal, 160, 40), "footer offers lines");
                        modal.HandleKey(KeyEvent.Char('l'));
                        MuxAssert.IsTrue(modal.Lines, "l toggles");
                        CellBuffer buffer = RenderBuffer(modal, 160, 40);
                        string text = Flatten(buffer);
                        MuxAssert.Contains("l bars", text, "footer offers bars back");
                        MuxAssert.Contains("· lines", text, "caption says lines");
                        MuxAssert.Contains("━ succeeded", text, "legend kept with a line swatch");
                        MuxAssert.AreEqual(0, BarColors(buffer).Count, "no bar blocks in lines mode");
                        HashSet<Color> lineColors = BrailleColors(buffer);
                        MuxAssert.AreEqual(2, lineColors.Count, "one line color per series (succeeded, failed)");
                        MuxAssert.IsTrue(TintColumn(buffer) >= 0, "cursor column still tinted");

                        // Unstacked: the Y axis max is the largest single series value (14 calls minus 2 errors), not the stack.
                        MuxAssert.Contains("12", text, "largest succeeded count");

                        // Seven buckets on a wide plot leave room for point markers.
                        MuxAssert.Contains("●", text, "point markers with few buckets");

                        modal.HandleKey(KeyEvent.Special(KeyCode.Enter));
                        MuxAssert.IsNotNull(modal.DrillDown, "drill-down still works in lines mode");
                        modal.HandleKey(KeyEvent.Special(KeyCode.Escape));

                        modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        MuxAssert.AreEqual(3, BrailleColors(RenderBuffer(modal, 160, 40)).Count, "metric-by-dimension lines: one per series, Other included");
                        for (int i = 0; i < 2; i++) modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        CellBuffer box = RenderBuffer(modal, 160, 40);
                        MuxAssert.Contains("Latency", Flatten(box), "latency page");
                        MuxAssert.AreEqual(0, BrailleColors(box).Count, "box plots are unaffected");
                        MuxAssert.DoesNotContain("l bars", Flatten(box), "no lines key on box plots");

                        UsageChartsModal start = new UsageChartsModal("Usage", _ => SampleData(), UsageRange.Day, initialLines: true);
                        MuxAssert.IsTrue(start.Lines, "initial lines");
                        return Task.CompletedTask;
                    })
                });
        }
    }
}
