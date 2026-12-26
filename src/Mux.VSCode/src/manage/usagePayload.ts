import * as vscode from 'vscode';
import { UsageBreakdownRow, UsageBucket, UsageDistribution, UsageEventRow, UsageHeatmap, UsageSeries } from '../api/types';
import {
    AxisLabelKind,
    SPLIT_TOP,
    USAGE_SPLIT_METRICS,
    UsageSplitMetricKey,
    axisLabelKind,
    breakdownBars,
    bucketWidthMs,
    callParts,
    drillWindow,
    formatCount,
    formatPercent,
    formatTokensCompact,
    formatUsd,
    heatmapCellWindow,
    heatmapColumnLabel,
    heatmapGrid,
    heatmapRowLabel,
    stackSplitSeries,
    tokenParts,
} from './usageCharts';
import { BreakdownPayload, Dist, DrillPayload, HeatmapPayload, SeriesPoint, SplitPayload, UsagePayload } from './usagePanelTypes';

// Shapes the server's usage responses into the localized payloads the usage webview draws.

const DAY_MS = 24 * 60 * 60 * 1000;

/** Shapes the timeseries, split and breakdown responses into the chart payloads (split and breakdown per metric). */
export function usageChartsPayload(
    range: string,
    buckets: UsageBucket[],
    split: UsageSeries[],
    breakdown: UsageBreakdownRow[],
    splitMetric: UsageSplitMetricKey,
): Pick<UsagePayload, 'series' | 'split' | 'breakdown' | 'splits' | 'breakdowns'> {
    const starts = buckets.map((b) => b.bucketStartUnixMs);
    const width = bucketWidthMs(starts, range);
    const kind = axisLabelKind(range, width, buckets.length);
    const series: SeriesPoint[] = buckets.map((b) => {
        const w = drillWindow(b.bucketStartUnixMs, width);
        const calls = callParts(b.metrics);
        const tokens = tokenParts(b.metrics);
        return {
            label: windowLabel(w.from, w.to, width),
            xlabel: axisLabel(b.bucketStartUnixMs, kind),
            from: w.from,
            to: w.to,
            ok: calls.ok,
            failed: calls.failed,
            errorRate: formatPercent(calls.errorRate),
            input: tokens.input,
            cached: tokens.cached,
            output: tokens.output,
            tokens: b.metrics.totalTokens ?? 0,
            cost: b.metrics.costUsd ?? 0,
            latency: dist(b.metrics.totalMsDist),
            ttft: dist(b.metrics.ttftMsDist),
            streaming: dist(b.metrics.streamMsDist),
            throughput: dist(b.metrics.throughputDist),
        };
    });

    const splits = {} as Record<UsageSplitMetricKey, SplitPayload[]>;
    const breakdowns = {} as Record<UsageSplitMetricKey, BreakdownPayload[]>;
    for (const metric of USAGE_SPLIT_METRICS) {
        splits[metric] = stackSplitSeries(split, buckets.length, SPLIT_TOP, metric).map((s) => ({
            label: s.isOther ? vscode.l10n.t('Other') : s.key,
            color: s.color,
            values: s.values,
        }));
        breakdowns[metric] = breakdownBars(breakdown, undefined, metric).map((b) => ({
            label: b.value,
            input: b.input,
            cached: b.cached,
            output: b.output,
            tokens: b.tokens,
            calls: b.calls,
            cost: b.cost,
            text: vscode.l10n.t('{0} tokens · {1} · {2} calls', formatTokensCompact(b.tokens), formatUsd(b.cost), formatCount(b.calls)),
        }));
    }

    return { series, split: splits[splitMetric], breakdown: breakdowns[splitMetric], splits, breakdowns };
}

/** Shapes the heatmap response (the shared clock-aligned grid) into the drawn grid with both axes labeled. */
export function usageHeatmapPayload(heat: UsageHeatmap | null): HeatmapPayload {
    const grid = heatmapGrid(heat);
    if (!heat || grid.rows === 0) {
        return { rows: 0, cols: 0, rowLabels: [], colLabels: [], anchors: [], evenAnchors: true, colGroup: 1, cells: [], max: 0, caption: '', note: '' };
    }
    const lay = heat.layout;
    const columnNames: Record<string, string> = {
        '5m': vscode.l10n.t('5 minutes starting'),
        '1h': vscode.l10n.t('hour of day'),
        '1d': vscode.l10n.t('day'),
        halfday: vscode.l10n.t('day of the week (AM, PM)'),
        '1w': vscode.l10n.t('week starting'),
        month: vscode.l10n.t('week (by month)'),
        period: vscode.l10n.t('period starting'),
    };
    const rowNames: Record<string, string> = {
        minute: vscode.l10n.t('minutes after the column start'),
        minuteofhour: vscode.l10n.t('minute of the hour'),
        hours: vscode.l10n.t('hours after the column start'),
        clock: vscode.l10n.t('time of day'),
        weekday: vscode.l10n.t('day of the week'),
        week: vscode.l10n.t('week starting'),
        weeks: vscode.l10n.t('weeks after the column start'),
    };
    const group = Math.max(1, lay.columnGroup || 1);
    const anchors = lay.columnLabelAnchors?.length ? lay.columnLabelAnchors : Array.from({ length: Math.ceil(grid.cols / group) }, (_, i) => i * group);
    return {
        rows: grid.rows,
        cols: grid.cols,
        rowLabels: Array.from({ length: grid.rows }, (_, r) => heatmapRowLabel(lay, r)),
        colLabels: Array.from({ length: grid.cols }, (_, c) => heatmapColumnLabel(lay, c)),
        anchors,
        evenAnchors: lay.columnKind !== 'month',
        colGroup: group,
        cells: grid.cells.map((c) => ({
            row: c.row, col: c.col, level: c.level, from: c.from, to: c.to, future: c.future, blank: c.blank,
            label: vscode.l10n.t('{0}: {1} tokens · {2} calls', heatmapCellWindow(lay, c.from), formatCount(c.tokens), formatCount(c.calls)),
        })),
        max: grid.max,
        caption: vscode.l10n.t('Columns: {0} · Rows: {1}', columnNames[lay.columnUnit] ?? columnNames.period, rowNames[lay.rowKind] ?? rowNames.weeks),
        note: vscode.l10n.t('peak {0} tokens', formatCount(grid.max)),
    };
}

// A compact x-axis label for a bucket start in the range's label format.
function axisLabel(unixMs: number, kind: AxisLabelKind): string {
    const d = new Date(unixMs);
    switch (kind) {
        case 'time':
            return d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
        case 'weekday-time':
            return `${d.toLocaleDateString([], { weekday: 'short' })} ${d.toLocaleTimeString([], { hour: '2-digit' })}`;
        case 'date-time':
            return `${d.toLocaleDateString([], { month: 'numeric', day: 'numeric' })} ${d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}`;
        default:
            return d.toLocaleDateString([], { month: 'numeric', day: 'numeric' });
    }
}

/**
 * A bucket's window for tooltips and the drill-down title: "date time – time" for sub-day buckets, the date for a
 * one-day bucket, and "date – date" for longer ones.
 */
export function windowLabel(from: number, to: number, widthMs: number): string {
    const start = new Date(from);
    const dateOpts: Intl.DateTimeFormatOptions = { year: 'numeric', month: 'short', day: 'numeric' };
    if (widthMs >= DAY_MS) {
        const first = start.toLocaleDateString([], dateOpts);
        return widthMs <= DAY_MS ? first : `${first} – ${new Date(to).toLocaleDateString([], dateOpts)}`;
    }
    const time: Intl.DateTimeFormatOptions = { hour: '2-digit', minute: '2-digit' };
    return `${start.toLocaleDateString([], dateOpts)} ${start.toLocaleTimeString([], time)} – ${new Date(to + 1).toLocaleTimeString([], time)}`;
}

/** One drill-down table row from a raw call. */
export function eventRow(e: UsageEventRow, widthMs: number): DrillPayload['rows'][number] {
    const at = new Date(e.timestampUnixMs);
    const failed = !e.success;
    let status = vscode.l10n.t('Succeeded');
    if (failed) {
        status = e.errorCode ? vscode.l10n.t('Failed ({0})', e.errorCode) : vscode.l10n.t('Failed');
    }
    return {
        time: widthMs >= DAY_MS ? at.toLocaleString() : at.toLocaleTimeString(),
        model: e.model || '\u2014',
        endpoint: e.endpointName || '\u2014',
        tokens: formatCount(e.totalTokens ?? 0),
        latency: typeof e.totalMs === 'number' ? `${formatCount(e.totalMs)} ms` : '\u2014',
        status,
        failed,
    };
}

function dist(d: UsageDistribution | undefined): Dist {
    if (!d) {
        return { min: 0, avg: 0, p95: 0, p99: 0, max: 0, count: 0 };
    }
    return { min: d.min ?? 0, avg: d.avg ?? 0, p95: d.p95 ?? 0, p99: d.p99 ?? 0, max: d.max ?? 0, count: d.count ?? 0 };
}
