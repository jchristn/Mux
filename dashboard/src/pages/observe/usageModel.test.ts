import { describe, expect, it } from 'vitest';
import type { UsageBucket, UsageDistribution, UsageMetrics, UsageSeries } from '../../api';
import {
  bucketWidth,
  chartCsv,
  chartMax,
  chartModel,
  drillWindow,
  hasData,
  isRange,
  quartiles,
  shadeOf,
  splitModel,
  usageQuery,
} from './usageModel';

const dist = (avg: number, max = avg * 2, count = 1): UsageDistribution => ({
  min: avg / 2,
  avg,
  p95: avg * 1.5,
  p99: avg * 1.8,
  max,
  count,
});
const metrics = (over: Partial<UsageMetrics> = {}): UsageMetrics => ({
  calls: 0,
  errors: 0,
  errorRate: 0,
  inputTokens: 0,
  cachedTokens: 0,
  outputTokens: 0,
  totalTokens: 0,
  costUsd: 0,
  cacheHitRate: 0,
  avgTtftMs: 0,
  p50TtftMs: 0,
  p95TtftMs: 0,
  p99TtftMs: 0,
  avgTotalMs: 0,
  p50TotalMs: 0,
  p95TotalMs: 0,
  p99TotalMs: 0,
  avgStreamMs: 0,
  avgTokensPerSec: 0,
  totalMsDist: dist(0, 0, 0),
  ttftMsDist: dist(0, 0, 0),
  streamMsDist: dist(0, 0, 0),
  throughputDist: dist(0, 0, 0),
  ...over,
});
const bucket = (start: number, over: Partial<UsageMetrics> = {}): UsageBucket => ({
  bucketStartUnixMs: start,
  metrics: metrics(over),
});

describe('usageQuery', () => {
  const f = { range: 'week' as const, endpoint: 'ollama', model: '', label: 'work', tag: 'team:core' };
  it('sends the range and every set filter', () => {
    expect(usageQuery(f)).toEqual({ range: 'week', endpoint: 'ollama', label: 'work', tag: 'team:core' });
  });
  it('replaces the range with a drill window', () => {
    expect(usageQuery(f, { fromUtc: 'a', toUtc: 'b' })).toEqual({
      fromUtc: 'a',
      toUtc: 'b',
      endpoint: 'ollama',
      label: 'work',
      tag: 'team:core',
    });
  });
  it('recognizes ranges', () => {
    expect(isRange('quarter')).toBe(true);
    expect(isRange('7d')).toBe(false);
    expect(isRange(null)).toBe(false);
  });
});

describe('buckets and drill windows', () => {
  it('uses the range width, or the gap for all', () => {
    expect(bucketWidth('day', [])).toBe(900_000);
    expect(bucketWidth('all', [bucket(0), bucket(86_400_000)])).toBe(86_400_000);
  });
  it('makes an end-exclusive ISO window', () => {
    expect(drillWindow(Date.UTC(2026, 0, 1), 3_600_000)).toEqual({
      fromUtc: '2026-01-01T00:00:00.000Z',
      toUtc: '2026-01-01T01:00:00.000Z',
    });
  });
});

describe('chartModel', () => {
  const buckets = [
    bucket(0, {
      calls: 3,
      errors: 1,
      inputTokens: 100,
      cachedTokens: 40,
      outputTokens: 20,
      totalTokens: 120,
      costUsd: 0.5,
    }),
    bucket(60_000),
  ];
  it('stacks tokens as uncached, cached, output', () => {
    const m = chartModel('tokens', buckets, [], 'tokens');
    expect(m.kind).toBe('stack');
    expect(m.points[0].values).toEqual([60, 40, 20]);
    expect(chartMax(m)).toBe(120);
    expect(hasData(m)).toBe(true);
  });
  it('splits calls into succeeded and failed', () => {
    expect(chartModel('calls', buckets, [], 'tokens').points[0].values).toEqual([2, 1]);
  });
  it('draws latency as a distribution', () => {
    const m = chartModel('latency', [bucket(0, { totalMsDist: dist(100, 400) })], [], 'tokens');
    expect(m.kind).toBe('dist');
    expect(chartMax(m)).toBe(400);
    expect(hasData(chartModel('latency', [bucket(0)], [], 'tokens'))).toBe(false);
  });
  it('folds split series by index with Other last', () => {
    const split: UsageSeries[] = [
      { key: 'a', isOther: false, buckets: [bucket(0, { totalTokens: 5, calls: 1 })] },
      { key: '', isOther: true, buckets: [bucket(0, { totalTokens: 2, calls: 4 })] },
    ];
    const m = splitModel([bucket(0)], split, 'calls');
    expect(m.series.map((s) => s.csv)).toEqual(['a', 'Other']);
    expect(m.series[1].label).toBe('usage.other');
    expect(m.points[0].values).toEqual([1, 4]);
    expect(m.format).toBe('number');
  });
});

describe('chartCsv', () => {
  it('writes a header and one row per bucket', () => {
    const m = chartModel('calls', [bucket(Date.UTC(2026, 0, 1), { calls: 2 })], [], 'tokens');
    expect(chartCsv(m, (s) => s.label)).toBe('bucket_start_utc,succeeded,failed\n2026-01-01T00:00:00.000Z,2,0\n');
  });
  it('quotes split names that need it', () => {
    const split: UsageSeries[] = [{ key: 'a,"b"', isOther: false, buckets: [bucket(0, { totalTokens: 1 })] }];
    expect(chartCsv(splitModel([bucket(0)], split, 'tokens'), (s) => s.label).split('\n')[0]).toBe(
      'bucket_start_utc,"a,""b"""',
    );
  });
});

describe('heatmap shading', () => {
  it('shades by quartile and keeps zero as no usage', () => {
    const t = quartiles([0, 1, 2, 3, 4, 5, 6, 7, 8]);
    expect(t).toEqual([2, 4, 6]);
    expect(shadeOf(0, t)).toBe(0);
    expect(shadeOf(1, t)).toBe(1);
    expect(shadeOf(5, t)).toBe(3);
    expect(shadeOf(8, t)).toBe(4);
    expect(quartiles([0, 0])).toEqual([]);
  });
});
