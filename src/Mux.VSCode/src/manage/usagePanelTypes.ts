import type { UsageBreakdownRow, UsageBucket, UsageHeatmap, UsageSeries, UsageSummary } from '../api/types';
import type { PricingSourceLine } from '../pricing/pricingText';
import type { FailureReason, UsageChartModeKey, UsageDimensionKey, UsageSplitMetricKey } from './usageCharts';

// The shapes the usage panel's host and webview exchange, and the data it keeps for export.

/** A min/avg/p95/p99/max distribution passed to the chart. */
export interface Dist {
    min: number;
    avg: number;
    p95: number;
    p99: number;
    max: number;
    count: number;
}

/** A per-bucket series point sent to the webview for charting. */
export interface SeriesPoint {
    label: string;
    xlabel: string;
    from: number;
    to: number;
    ok: number;
    failed: number;
    errorRate: string;
    input: number;
    cached: number;
    output: number;
    tokens: number;
    cost: number;
    latency: Dist;
    ttft: Dist;
    streaming: Dist;
    throughput: Dist;
}

/** One stacked series of the "<Metric> by" chart. */
export interface SplitPayload {
    label: string;
    color: number;
    values: number[];
}

/** One bar of the "Usage by" chart. */
export interface BreakdownPayload {
    label: string;
    input: number;
    cached: number;
    output: number;
    tokens: number;
    calls: number;
    cost: number;
    text: string;
}

/** The token heatmap: the clock-aligned grid (columns the x-axis, rows the y-axis), its axis labels, and its captions. */
export interface HeatmapPayload {
    rows: number;
    cols: number;
    /** One label per row (the y-axis). */
    rowLabels: string[];
    /** One label per column (the x-axis); the webview thins them to the width it has. */
    colLabels: string[];
    /** The columns that may carry a label; whether they are evenly spaced (thinned by stride) or not (month starts). */
    anchors: number[];
    evenAnchors: boolean;
    /** Consecutive columns sharing one label (2 for half-days: each weekday labeled once, over its AM column). */
    colGroup: number;
    cells: { row: number; col: number; level: number; label: string; from: number; to: number; future: boolean; blank: boolean }[];
    max: number;
    caption: string;
    note: string;
}

/** The payload the host posts to the usage webview. */
export interface UsagePayload {
    type: 'usage';
    seq: number;
    enabled: boolean;
    range: string;
    endpoint: string;
    model: string;
    dimension: string;
    /** The "<Metric> by" metric and the lines/bars mode, restored when the panel reopens. */
    splitMetric: UsageSplitMetricKey;
    mode: UsageChartModeKey;
    endpoints: string[];
    models: string[];
    kpis: { label: string; value: string }[];
    series: SeriesPoint[];
    /** The split series and the breakdown bars for the current metric. */
    split: SplitPayload[];
    breakdown: BreakdownPayload[];
    /** The split series and breakdown bars for every metric, so the metric picker switches without a reload. */
    splits: Record<UsageSplitMetricKey, SplitPayload[]>;
    breakdowns: Record<UsageSplitMetricKey, BreakdownPayload[]>;
    failures: FailureReason[];
    heatmap: HeatmapPayload;
    /** Where usage cost comes from, shown above the charts with a Refresh button; null when the server has no pricing route. */
    pricing: PricingSourceLine | null;
}

/** The calls of one bucket, posted for the drill-down table. */
export interface DrillPayload {
    type: 'drill';
    seq: number;
    title: string;
    rows: { time: string; model: string; endpoint: string; tokens: string; latency: string; status: string; failed: boolean }[];
    note: string;
    error: boolean;
}

/** A message from the webview. */
export interface PanelMessage {
    type: string;
    range?: string;
    endpoint?: string;
    model?: string;
    dimension?: string;
    splitMetric?: string;
    mode?: string;
    tab?: string;
    dataUrl?: string;
    from?: number;
    to?: number;
    seq?: number;
}

/** The raw responses of the last load, kept for CSV export. */
export interface LoadedData {
    range: string;
    dimension: UsageDimensionKey;
    summary: UsageSummary;
    buckets: UsageBucket[];
    split: UsageSeries[];
    breakdown: UsageBreakdownRow[];
    heatmap: UsageHeatmap | null;
}
