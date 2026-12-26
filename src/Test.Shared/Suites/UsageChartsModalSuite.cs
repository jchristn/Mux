namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Cli.App;
    using Mux.Core.Telemetry;
    using Touchstone.Core;
    using TUIKit.Input;
    using static Test.Shared.Support.UsageChartsFixture;
    using static Test.Shared.Support.UsageChartsScreen;

    /// <summary>
    /// Touchstone suite for the keys and state of <see cref="UsageChartsModal"/>: the ten pages in spec order render with data
    /// and with empty data; number keys 1-7 switch the range; the bucket cursor highlights a column and Enter opens the
    /// drill-down calls list; the footer fits narrow terminals; e exports CSV; Esc closes. The charts themselves are covered
    /// by <see cref="UsageChartsModalPagesSuite"/> and <see cref="UsageChartsModalHeatmapSuite"/>.
    /// </summary>
    public static class UsageChartsModalSuite
    {
        private const string SuiteId = "UsageChartsModal";

        /// <summary>
        /// Builds the usage-charts-modal suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/> for the usage-charts-modal cases.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(
                SuiteId,
                "Usage charts modal: paging, ranges, bucket cursor, drill-down, footer, and export",
                new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(SuiteId, "PagesInSpecOrder", "Right/Tab page through the ten charts in spec order and Left/Shift+Tab page back", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = NewModal();
                        string[] titles =
                        {
                            "Calls over time", "Tokens by type", "Tokens by model", "Cost over time", "Latency (ms)",
                            "Time to first token (ms)", "Streaming time (ms)", "Throughput (tokens/s)", "Usage by model", "Token activity heatmap"
                        };
                        MuxAssert.AreEqual(10, UsageChartsModal.PageCount, "page count");
                        for (int i = 0; i < titles.Length; i++)
                        {
                            string text = Render(modal, 120, 40);
                            MuxAssert.Contains(titles[i], text, "page " + i + " title");
                            MuxAssert.Contains("page " + (i + 1) + "/10", text, "page indicator " + i);
                            modal.HandleKey(i % 2 == 0 ? KeyEvent.Special(KeyCode.Right) : KeyEvent.Special(KeyCode.Tab));
                        }

                        MuxAssert.AreEqual(0, modal.Page, "wraps to the first page");
                        modal.HandleKey(KeyEvent.Special(KeyCode.Left));
                        MuxAssert.AreEqual(9, modal.Page, "left wraps to the heatmap");
                        modal.HandleKey(KeyEvent.Special(KeyCode.Tab, KeyModifiers.Shift));
                        MuxAssert.AreEqual(8, modal.Page, "shift+tab pages back");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "EmptyDataEveryPage", "Every page shows the no-usage state for an empty range", (CancellationToken ct) =>
                    {
                        UsageChartData empty = new UsageChartData();
                        for (int i = 0; i < 5; i++)
                        {
                            empty.BucketStartsUnixMs.Add(Start + i * HourMs);
                            empty.BucketLabels.Add("t" + i);
                            empty.Buckets.Add(new UsageMetrics());
                        }

                        foreach (UsageChartData data in new[] { new UsageChartData(), empty })
                        {
                            UsageChartsModal modal = new UsageChartsModal("Usage", _ => data, UsageRange.Day, (d, dim) => new UsageDimensionData());
                            for (int page = 0; page < UsageChartsModal.PageCount; page++)
                            {
                                MuxAssert.Contains("No usage in this range.", Render(modal, 120, 40), "empty state on page " + page);
                                modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                            }
                        }

                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "NumberKeysSwitchAllSevenRanges", "Number keys 1-7 select hour, day, week, month, quarter, year, and all, re-querying the provider", (CancellationToken ct) =>
                    {
                        UsageRange requested = UsageRange.Day;
                        int dimensionCalls = 0;
                        UsageChartsModal modal = new UsageChartsModal("Usage", r => { requested = r; return SampleData(); }, UsageRange.Day, (d, dim) => { dimensionCalls++; return DimensionData(dim); });
                        UsageRange[] ranges = { UsageRange.Hour, UsageRange.Day, UsageRange.Week, UsageRange.Month, UsageRange.Quarter, UsageRange.Year, UsageRange.All };
                        string[] labels = { "Last hour", "Last day", "Last week", "Last month", "Last quarter", "Last year", "All time (1 hour buckets)" };
                        for (int i = 0; i < ranges.Length; i++)
                        {
                            int before = dimensionCalls;
                            modal.HandleKey(KeyEvent.Char('1' + i));
                            MuxAssert.AreEqual(ranges[i], requested, "provider queried for key " + (i + 1));
                            MuxAssert.AreEqual(ranges[i], modal.Range, "range for key " + (i + 1));
                            MuxAssert.AreEqual(before + 1, dimensionCalls, "dimension data reloaded for key " + (i + 1));
                            MuxAssert.Contains(labels[i], Render(modal, 120, 40), "range label for key " + (i + 1));
                        }

                        modal.HandleKey(KeyEvent.Char('8'));
                        MuxAssert.AreEqual(UsageRange.All, modal.Range, "8 is not a range key");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "BucketCursorHighlightsAndMoves", "The bucket cursor starts on the newest bucket, moves with [ ] Home End and PgUp/PgDn, and highlights its column", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = NewModal();
                        MuxAssert.AreEqual(6, modal.Cursor, "starts on the newest bucket");
                        int first = TintColumn(RenderBuffer(modal, 120, 40));
                        MuxAssert.IsTrue(first > 0, "cursor column highlighted");
                        MuxAssert.Contains("▸ " + UsageChartFormat.BucketWindow(Start + 6 * HourMs, HourMs), Render(modal, 120, 40), "detail names the bucket window");
                        modal.HandleKey(KeyEvent.Char('['));
                        MuxAssert.AreEqual(5, modal.Cursor, "[ moves back");
                        int second = TintColumn(RenderBuffer(modal, 120, 40));
                        MuxAssert.IsTrue(second < first, "highlight moves left");
                        modal.HandleKey(KeyEvent.Char(']'));
                        modal.HandleKey(KeyEvent.Char(']'));
                        MuxAssert.AreEqual(6, modal.Cursor, "] stops at the newest bucket");
                        modal.HandleKey(KeyEvent.Special(KeyCode.Home));
                        MuxAssert.AreEqual(0, modal.Cursor, "Home");
                        modal.HandleKey(KeyEvent.Special(KeyCode.End));
                        MuxAssert.AreEqual(6, modal.Cursor, "End");
                        for (int page = 1; page < 8; page++)
                        {
                            modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                            MuxAssert.IsTrue(TintColumn(RenderBuffer(modal, 120, 40)) > 0, "highlight on over-time page " + page);
                        }

                        UsageChartData wide = new UsageChartData { BucketMs = 60_000L };
                        for (int i = 0; i < 60; i++)
                        {
                            wide.BucketStartsUnixMs.Add(Start + i * 60_000L);
                            wide.BucketLabels.Add("t" + i);
                            wide.Buckets.Add(new UsageMetrics { Calls = 1, TotalTokens = 10, InputTokens = 10 });
                        }

                        UsageChartsModal paged = new UsageChartsModal("Usage", _ => wide, UsageRange.Hour);
                        string last = Render(paged, 40, 24);
                        MuxAssert.Contains("t59", last, "newest buckets visible first");
                        paged.HandleKey(KeyEvent.Special(KeyCode.PageUp));
                        string earlier = Render(paged, 40, 24);
                        MuxAssert.IsTrue(earlier != last, "PgUp shows earlier buckets");
                        MuxAssert.IsTrue(paged.Cursor < 59, "cursor follows the page");
                        paged.HandleKey(KeyEvent.Special(KeyCode.PageDown));
                        MuxAssert.Contains("t59", Render(paged, 40, 24), "PgDn returns to the newest buckets");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "DrillDownListsBucketCalls", "Enter opens the calls in the cursor's bucket window; Esc returns to the charts and a second Esc closes", (CancellationToken ct) =>
                    {
                        long from = 0, to = 0;
                        UsageChartsModal modal = new UsageChartsModal("Usage", _ => SampleData(), UsageRange.Day, null, (f, t) =>
                        {
                            from = f;
                            to = t;
                            return CallsPage(40);
                        });
                        modal.HandleKey(KeyEvent.Char('['));
                        modal.HandleKey(KeyEvent.Special(KeyCode.Enter));
                        MuxAssert.IsNotNull(modal.DrillDown, "drill-down open");
                        MuxAssert.AreEqual(Start + 5 * HourMs, from, "window starts at the bucket");
                        MuxAssert.AreEqual(Start + 6 * HourMs - 1, to, "window ends at the bucket's last millisecond");
                        string text = Render(modal, 120, 40);
                        MuxAssert.Contains("Calls " + UsageChartFormat.BucketWindow(Start + 5 * HourMs, HourMs), text, "title names the window");
                        foreach (string column in new[] { "Time", "Model", "Endpoint", "Tokens", "Latency", "Status" }) MuxAssert.Contains(column, text, "column " + column);
                        MuxAssert.Contains("gpt-test", text, "model");
                        MuxAssert.Contains("ep-main", text, "endpoint");
                        MuxAssert.Contains("rate_limited", text, "error code");
                        MuxAssert.Contains("ok", text, "success status");
                        MuxAssert.Contains("1.5s", text, "latency");
                        MuxAssert.Contains("of 50", text, "total count shown");
                        MuxAssert.IsTrue(modal.DrillDown!.RowCount == 40, "rows loaded");
                        modal.HandleKey(KeyEvent.Special(KeyCode.PageDown));
                        MuxAssert.IsTrue(modal.DrillDown!.Offset > 0, "drill-down scrolls");
                        modal.HandleKey(KeyEvent.Char('3'));
                        MuxAssert.AreEqual(UsageRange.Day, modal.Range, "keys go to the drill-down while it is open");
                        modal.HandleKey(KeyEvent.Special(KeyCode.Escape));
                        MuxAssert.IsNull(modal.DrillDown, "Esc returns to the charts");
                        MuxAssert.IsFalse(modal.Completion.IsCompleted, "charts stay open");
                        MuxAssert.Contains("Calls over time", Render(modal, 120, 40), "charts visible again");
                        modal.HandleKey(KeyEvent.Special(KeyCode.Escape));
                        MuxAssert.IsTrue(modal.Completion.IsCompleted, "second Esc closes");

                        UsageChartsModal failing = new UsageChartsModal("Usage", _ => SampleData(), UsageRange.Day, null, (f, t) => throw new InvalidOperationException("db locked"));
                        failing.HandleKey(KeyEvent.Special(KeyCode.Enter));
                        MuxAssert.Contains("db locked", Render(failing, 120, 40), "drill-down errors surface");

                        UsageChartsModal noCalls = new UsageChartsModal("Usage", _ => SampleData(), UsageRange.Day, null, (f, t) => new UsageEventPage());
                        noCalls.HandleKey(KeyEvent.Special(KeyCode.Enter));
                        MuxAssert.Contains("No calls in this bucket.", Render(noCalls, 120, 40), "empty bucket");

                        UsageChartsModal heatmap = NewModal();
                        heatmap.HandleKey(KeyEvent.Special(KeyCode.Left));
                        heatmap.HandleKey(KeyEvent.Special(KeyCode.Enter));
                        MuxAssert.IsNull(heatmap.DrillDown, "no drill-down from the heatmap");
                        MuxAssert.IsFalse(heatmap.Completion.IsCompleted, "Enter does not close the charts");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "FooterListsKeysAndFitsNarrow", "The footer lists the page's keys and trims hints, never past the width, keeping Esc close", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = NewModal();
                        string wide = Render(modal, 160, 40);
                        foreach (string hint in new[] { "←/→ page", "1-7 hour/day/week/month/quarter/year/all", "[ ] bucket", "Enter calls", "Esc close" }) MuxAssert.Contains(hint, wide, "wide footer: " + hint);
                        string narrow = Render(modal, 60, 30);
                        MuxAssert.Contains("Esc close", narrow, "narrow footer keeps Esc");
                        MuxAssert.Contains("1-7 range", narrow, "narrow footer shortens range hint");
                        foreach (int width in new[] { 20, 30, 44, 80 })
                        {
                            for (int page = 0; page < UsageChartsModal.PageCount; page++)
                            {
                                string[] lines = Render(modal, width, 30).Split('\n');
                                string footer = lines[30 - 2];
                                MuxAssert.IsTrue(footer.Contains("Esc", StringComparison.Ordinal) || width < 24, "Esc hint kept at width " + width + " page " + page);
                                modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                            }
                        }

                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "ProviderErrorSurfaces", "A provider failure is shown rather than thrown", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = new UsageChartsModal("Usage", r => throw new InvalidOperationException("db locked"), UsageRange.Day);
                        string rendered = Render(modal, 120, 40);
                        MuxAssert.Contains("Failed to read usage", rendered, "error surfaced");
                        MuxAssert.Contains("db locked", rendered, "error detail surfaced");
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "NarrowSurfaceDoesNotThrow", "Every page and the drill-down render onto tiny surfaces without throwing", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = new UsageChartsModal("Usage", _ => SampleData(), UsageRange.Day, (d, dim) => DimensionData(dim), (f, t) => CallsPage(5));
                        for (int page = 0; page < UsageChartsModal.PageCount; page++)
                        {
                            for (int width = 1; width < 50; width += 3)
                                for (int height = 1; height < 22; height += 2) Render(modal, width, height);
                            modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                        }

                        modal.HandleKey(KeyEvent.Special(KeyCode.Enter));
                        for (int width = 1; width < 50; width += 3)
                            for (int height = 1; height < 22; height += 2) Render(modal, width, height);
                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "ExportWritesCsvAndShowsPath", "e writes the page's CSV into the exports folder, names it by chart and range, and shows the full path", (CancellationToken ct) =>
                    {
                        string dir = Path.Combine(Path.GetTempPath(), "mux-usage-export-" + Guid.NewGuid().ToString("N"));
                        try
                        {
                            UsageChartsModal modal = new UsageChartsModal("Usage", _ => SampleData(), UsageRange.Day, (d, dim) => DimensionData(dim), null, exportDirectory: dir);
                            MuxAssert.Contains("e export CSV", Render(modal, 160, 40), "footer advertises export");
                            modal.HandleKey(KeyEvent.Char('e'));
                            string? path = modal.LastExportPath;
                            MuxAssert.IsNotNull(path, "exported");
                            MuxAssert.IsTrue(File.Exists(path!), "file written");
                            MuxAssert.AreEqual(Path.GetFullPath(dir), Path.GetDirectoryName(path!), "into the exports folder");
                            MuxAssert.IsTrue(Regex.IsMatch(Path.GetFileName(path!), "^mux-usage-calls-day-\\d{8}-\\d{6}\\.csv$"), "file name: " + Path.GetFileName(path!));
                            List<UsageBucket> buckets = new List<UsageBucket>();
                            UsageChartData sample = SampleData();
                            for (int i = 0; i < sample.Buckets.Count; i++) buckets.Add(new UsageBucket { BucketStartUnixMs = sample.BucketStartsUnixMs[i], Metrics = sample.Buckets[i] });
                            MuxAssert.AreEqual(UsageCsv.Calls(buckets, HourMs), File.ReadAllText(path!), "content is the shared CSV format");
                            MuxAssert.Contains("Saved CSV: ", modal.Notice, "notice");
                            string shown = Render(modal, 400, 40);
                            MuxAssert.Contains(path!, shown, "full path in the footer");
                            modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                            MuxAssert.AreEqual(string.Empty, modal.Notice, "next key clears the notice");

                            modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                            modal.HandleKey(KeyEvent.Char('m'));
                            modal.HandleKey(KeyEvent.Char('e'));
                            MuxAssert.Contains("mux-usage-calls-by-model-day-", Path.GetFileName(modal.LastExportPath!), "split file name follows metric and dimension");
                            string split = File.ReadAllText(modal.LastExportPath!);
                            MuxAssert.IsTrue(split.StartsWith("bucket_start,bucket_end,model-a,model-b,Other\n", StringComparison.Ordinal), "split header");
                            MuxAssert.Contains(",3,6,9\n", split, "calls per series in the third bucket");

                            for (int i = 0; i < 6; i++) modal.HandleKey(KeyEvent.Special(KeyCode.Right));
                            modal.HandleKey(KeyEvent.Char('e'));
                            MuxAssert.Contains("mux-usage-usage-by-model-day-", Path.GetFileName(modal.LastExportPath!), "usage by file name");
                            MuxAssert.Contains(",model,calls,failed,", File.ReadAllText(modal.LastExportPath!), "usage by header");

                            UsageChartsModal empty = new UsageChartsModal("Usage", _ => new UsageChartData(), UsageRange.Week, exportDirectory: dir);
                            int before = Directory.GetFiles(dir).Length;
                            empty.HandleKey(KeyEvent.Char('e'));
                            MuxAssert.IsNull(empty.LastExportPath, "no data disables export");
                            MuxAssert.Contains("Nothing to export", empty.Notice, "explains why");
                            MuxAssert.AreEqual(before, Directory.GetFiles(dir).Length, "no file written");

                            UsageHeatmapLayout layout = UsageHeatmapLayout.Compute(UsageRange.Day, HeatNow, 0);
                            UsageChartsModal heat = new UsageChartsModal("Usage", _ => HeatmapData(layout), UsageRange.Day, exportDirectory: dir);
                            heat.HandleKey(KeyEvent.Special(KeyCode.Left));
                            heat.HandleKey(KeyEvent.Char('e'));
                            MuxAssert.Contains("mux-usage-heatmap-day-", Path.GetFileName(heat.LastExportPath!), "heatmap file name");
                            MuxAssert.AreEqual(UsageCsv.Heatmap(HeatmapData(layout).Heatmap), File.ReadAllText(heat.LastExportPath!), "heatmap cells");
                        }
                        finally
                        {
                            if (Directory.Exists(dir)) Directory.Delete(dir, true);
                        }

                        return Task.CompletedTask;
                    }),

                    new TestCaseDescriptor(SuiteId, "EscClosesModal", "Esc closes the modal with a null result", (CancellationToken ct) =>
                    {
                        UsageChartsModal modal = NewModal();
                        bool handled = modal.HandleKey(KeyEvent.Special(KeyCode.Escape));
                        MuxAssert.IsTrue(handled, "Esc handled");
                        MuxAssert.IsTrue(modal.Completion.IsCompleted, "modal completed");
                        return Task.CompletedTask;
                    })
                });
        }
    }
}
