/**
 * Pure logic for the Usage page: ranges and filters to API queries, chart series per tab, the drill-down window of a
 * bucket, and CSV export. Shared with tests.
 */
import type { UsageBucket, UsageDistribution, UsageMetrics, UsageSeries } from '../../api';

export const USAGE_RANGES = ['hour', 'day', 'week', 'month', 'quarter', 'year', 'all'] as const;
export type UsageRange = (typeof USAGE_RANGES)[number];

/** Bucket width per range, as the server draws them (`UsageQuery`); `all` is measured from the buckets. */
export const RANGE_BUCKET_MS: Record<Exclude<UsageRange, 'all'>, number> = {
  hour: 60_000,
  day: 900_000,
  week: 7_200_000,
  month: 43_200_000,
  quarter: 86_400_000,
  year: 604_800_000,
};

export const CHART_TABS = [
  'tokens',
  'calls',
  'cost',
  'split',
  'latency',
  'ttft',
  'stream',
  'throughput',
  'heatmap',
] as const;
export type ChartTab = (typeof CHART_TABS)[number];

export const DIMENSIONS = ['model', 'endpoint', 'provider', 'callkind'] as const;
export type Dimension = (typeof DIMENSIONS)[number];
/** The breakdown route spells call kind `callKind` and has no provider. */
export const BREAKDOWN_DIMENSION: Record<Dimension, string> = {
  model: 'model',
  endpoint: 'endpoint',
  provider: 'endpoint',
  callkind: 'callKind',
};

export type SplitMetric = 'tokens' | 'calls' | 'cost';

export interface UsageFilterState {
  range: UsageRange;
  endpoint: string;
  model: string;
  label: string;
  tag: string;
}

/** A time window narrower than the range (a chart bar or heatmap cell): ISO UTC, end exclusive. */
export interface DrillWindow {
  fromUtc: string;
  toUtc: string;
}

type Query = Record<string, string | number | undefined>;

export function isRange(value: string | null): value is UsageRange {
  return !!value && (USAGE_RANGES as readonly string[]).includes(value);
}

/** The filters shared by every usage route; a drill window replaces the range keyword. */
export function usageQuery(f: UsageFilterState, drill?: DrillWindow | null): Query {
  const query: Query = drill ? { fromUtc: drill.fromUtc, toUtc: drill.toUtc } : { range: f.range };
  if (f.endpoint) query.endpoint = f.endpoint;
  if (f.model) query.model = f.model;
  if (f.label) query.label = f.label;
  if (f.tag) query.tag = f.tag;
  return query;
}

/** The width of the buckets in a series: the range's width, or the gap between the first two buckets. */
export function bucketWidth(range: UsageRange, buckets: { bucketStartUnixMs: number }[]): number {
  if (range !== 'all') return RANGE_BUCKET_MS[range];
  if (buckets.length >= 2) return Math.max(60_000, buckets[1].bucketStartUnixMs - buckets[0].bucketStartUnixMs);
  return RANGE_BUCKET_MS.year;
}

export function drillWindow(startMs: number, widthMs: number): DrillWindow {
  return { fromUtc: new Date(startMs).toISOString(), toUtc: new Date(startMs + widthMs).toISOString() };
}

/** One drawn column: its start, and either stacked values (one per series) or a distribution. */
export interface ChartPoint {
  startMs: number;
  values: number[];
  dist?: UsageDistribution;
  metrics?: UsageMetrics;
}

export interface SeriesDef {
  /** Catalog key, or a literal name (a split value) when `literal` is set. */
  label: string;
  literal?: boolean;
  color: string;
  csv: string;
}

export interface ChartModel {
  kind: 'stack' | 'dist';
  format: 'number' | 'tokens' | 'usd' | 'ms' | 'rate';
  series: SeriesDef[];
  points: ChartPoint[];
}

const nonNegative = (v: number) => (v > 0 ? v : 0);

/** Uncached input: the input tokens the cache did not cover. */
export function uncachedInput(m: UsageMetrics): number {
  return nonNegative(m.inputTokens - m.cachedTokens);
}

export function metricOf(m: UsageMetrics, metric: SplitMetric): number {
  return nonNegative(metric === 'calls' ? m.calls : metric === 'cost' ? m.costUsd : m.totalTokens);
}

const SPLIT_COLORS = [
  'var(--series-1)',
  'var(--series-2)',
  'var(--series-3)',
  'var(--series-4)',
  'var(--series-5)',
  'var(--series-6)',
];

/** The chart for a tab from the total series (and the split series for the split tab). */
export function chartModel(
  tab: ChartTab,
  buckets: UsageBucket[],
  split: UsageSeries[],
  metric: SplitMetric,
): ChartModel {
  const points = (values: (m: UsageMetrics) => number[]): ChartPoint[] =>
    buckets.map((b) => ({ startMs: b.bucketStartUnixMs, values: values(b.metrics), metrics: b.metrics }));
  const dist = (
    pick: (m: UsageMetrics) => UsageDistribution,
    format: ChartModel['format'],
    color: string,
    label: string,
  ): ChartModel => ({
    kind: 'dist',
    format,
    series: [{ label, color, csv: label }],
    points: buckets.map((b) => ({
      startMs: b.bucketStartUnixMs,
      values: [],
      dist: pick(b.metrics),
      metrics: b.metrics,
    })),
  });
  switch (tab) {
    case 'calls':
      return {
        kind: 'stack',
        format: 'number',
        series: [
          { label: 'usage.seriesSucceeded', color: 'var(--color-success)', csv: 'succeeded' },
          { label: 'usage.seriesFailed', color: 'var(--color-danger)', csv: 'failed' },
        ],
        points: points((m) => [nonNegative(m.calls - m.errors), nonNegative(m.errors)]),
      };
    case 'cost':
      return {
        kind: 'stack',
        format: 'usd',
        series: [{ label: 'usage.seriesCost', color: 'var(--series-4)', csv: 'cost_usd' }],
        points: points((m) => [nonNegative(m.costUsd)]),
      };
    case 'latency':
      return dist((m) => m.totalMsDist, 'ms', 'var(--series-1)', 'usage.tabLatency');
    case 'ttft':
      return dist((m) => m.ttftMsDist, 'ms', 'var(--series-4)', 'usage.tabTtft');
    case 'stream':
      return dist((m) => m.streamMsDist, 'ms', 'var(--series-5)', 'usage.tabStream');
    case 'throughput':
      return dist((m) => m.throughputDist, 'rate', 'var(--series-2)', 'usage.tabThroughput');
    case 'split':
      return splitModel(buckets, split, metric);
    default:
      return {
        kind: 'stack',
        format: 'tokens',
        series: [
          { label: 'usage.seriesPrompt', color: 'var(--series-1)', csv: 'uncached_input' },
          { label: 'usage.seriesCached', color: 'var(--series-2)', csv: 'cached_input' },
          { label: 'usage.seriesOutput', color: 'var(--series-3)', csv: 'output' },
        ],
        points: points((m) => [uncachedInput(m), nonNegative(m.cachedTokens), nonNegative(m.outputTokens)]),
      };
  }
}

/** One stacked series per split value (top N in rank colors, then a grey Other), aligned by bucket index. */
export function splitModel(buckets: UsageBucket[], split: UsageSeries[], metric: SplitMetric): ChartModel {
  let rank = 0;
  const series: SeriesDef[] = split.map((s) =>
    s.isOther
      ? { label: 'usage.other', color: 'var(--series-other)', csv: 'Other' }
      : { label: s.key || '-', literal: true, color: SPLIT_COLORS[rank++ % SPLIT_COLORS.length], csv: s.key || '-' },
  );
  const count = Math.max(buckets.length, ...split.map((s) => s.buckets.length));
  const points: ChartPoint[] = [];
  for (let i = 0; i < count; i++) {
    const start = buckets[i]?.bucketStartUnixMs ?? split.find((s) => s.buckets[i])?.buckets[i].bucketStartUnixMs ?? 0;
    points.push({
      startMs: start,
      values: split.map((s) => (s.buckets[i] ? metricOf(s.buckets[i].metrics, metric) : 0)),
    });
  }
  return {
    kind: 'stack',
    format: metric === 'cost' ? 'usd' : metric === 'calls' ? 'number' : 'tokens',
    series,
    points,
  };
}

/** Whether a chart has anything to draw. */
export function hasData(model: ChartModel): boolean {
  return model.points.some((p) => (model.kind === 'dist' ? (p.dist?.count ?? 0) > 0 : p.values.some((v) => v > 0)));
}

/** The largest stacked total or distribution maximum, for the y axis. */
export function chartMax(model: ChartModel): number {
  let max = 0;
  for (const p of model.points) {
    const v = model.kind === 'dist' ? (p.dist?.max ?? 0) : p.values.reduce((a, b) => a + b, 0);
    if (v > max) max = v;
  }
  return max;
}

function csvCell(value: string | number): string {
  const text = String(value);
  return /[",\n]/.test(text) ? '"' + text.replace(/"/g, '""') + '"' : text;
}

/** The chart's data as CSV: one row per bucket, start time in ISO UTC, then each series or the distribution. */
export function chartCsv(model: ChartModel, seriesName: (s: SeriesDef) => string): string {
  const head =
    model.kind === 'dist'
      ? ['bucket_start_utc', 'min', 'avg', 'p95', 'p99', 'max', 'count']
      : ['bucket_start_utc', ...model.series.map((s) => (s.literal ? seriesName(s) : s.csv))];
  const rows = model.points.map((p) => {
    const start = new Date(p.startMs).toISOString();
    if (model.kind === 'dist') {
      const d = p.dist ?? { min: 0, avg: 0, p95: 0, p99: 0, max: 0, count: 0 };
      return [start, d.min, d.avg, d.p95, d.p99, d.max, d.count];
    }
    return [start, ...p.values];
  });
  return [head, ...rows].map((row) => row.map(csvCell).join(',')).join('\n') + '\n';
}

/** Quartile thresholds of the nonzero cells, for heatmap shading (0 is "no usage", 1 to 4 are the quartiles). */
export function quartiles(values: number[]): number[] {
  const sorted = values.filter((v) => v > 0).sort((a, b) => a - b);
  if (!sorted.length) return [];
  const at = (q: number) => sorted[Math.min(sorted.length - 1, Math.floor(q * (sorted.length - 1)))];
  return [at(0.25), at(0.5), at(0.75)];
}

export function shadeOf(value: number, thresholds: number[]): number {
  if (value <= 0) return 0;
  let level = 1;
  for (const t of thresholds) if (value > t) level++;
  return Math.min(4, level);
}
