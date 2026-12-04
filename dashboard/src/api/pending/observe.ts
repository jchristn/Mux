/**
 * Typed REST calls and wire types for the observe page group: usage analytics (`/usage/*`) and run cancellation.
 * Request history, audit, pricing, and the run list are in core.ts. Usage routes take a `range` keyword or an
 * explicit `fromUtc`/`toUtc` window (ISO 8601 UTC, end exclusive), plus endpoint, model, label, and tag filters.
 */
import type { Page } from '../../types';
import type { ApiClient } from '../client';
import type { DeletedCountResponse } from '../types';

const API = '/v3.0/api';
const seg = encodeURIComponent;
type Query = Record<string, string | number | boolean | null | undefined>;

/** A distribution of one measurement across the calls in a window. */
export interface UsageDistribution {
  min: number;
  avg: number;
  p95: number;
  p99: number;
  max: number;
  count: number;
}

/** Totals and distributions for a window or a bucket. */
export interface UsageMetrics {
  calls: number;
  errors: number;
  errorRate: number;
  inputTokens: number;
  cachedTokens: number;
  outputTokens: number;
  totalTokens: number;
  costUsd: number;
  cacheHitRate: number;
  avgTtftMs: number;
  avgTotalMs: number;
  avgStreamMs: number;
  avgTokensPerSec: number;
  totalMsDist: UsageDistribution;
  ttftMsDist: UsageDistribution;
  streamMsDist: UsageDistribution;
  throughputDist: UsageDistribution;
}

export interface UsageSummary {
  fromUnixMs: number;
  toUnixMs: number;
  metrics: UsageMetrics;
}

export interface UsageBucket {
  bucketStartUnixMs: number;
  metrics: UsageMetrics;
}

/** One value of a split dimension over time; `isOther` folds every value past the top N. */
export interface UsageSeries {
  key: string;
  isOther: boolean;
  buckets: UsageBucket[];
}

export interface UsageBreakdownRow {
  dimension: string;
  value: string;
  metrics: UsageMetrics;
}

export interface UsageErrorCount {
  errorCode: string;
  count: number;
}

export interface UsageTag {
  key: string;
  value: string;
}

export interface UsageFilters {
  enabled: boolean;
  endpoints: string[];
  models: string[];
  labels?: string[];
  tags?: UsageTag[];
}

export interface UsageHeatmapLayout {
  range: string;
  rows: number;
  columns: number;
  cellCount: number;
  bucketMs: number;
  columnKind: string;
  rowKind: string;
  columnLabels?: string[];
  rowLabels?: string[];
  cellStartsUnixMs?: number[];
  outsideWindow?: boolean[];
  caption?: string;
}

/** Cells are row-major: cell `r * columns + c`. */
export interface UsageHeatmap {
  layout: UsageHeatmapLayout;
  totalTokens: number[];
  calls: number[];
}

/** One recorded model call. */
export interface UsageEvent {
  id: number;
  timestampUnixMs: number;
  runId?: string | null;
  sessionId?: string | null;
  callKind: string;
  command?: string | null;
  endpointName: string;
  adapterType: string;
  model: string;
  inputTokens: number;
  cachedTokens: number;
  outputTokens: number;
  reasoningTokens: number;
  totalTokens: number;
  timeToFirstTokenMs?: number | null;
  streamingMs?: number | null;
  totalMs?: number | null;
  tokensPerSecond?: number | null;
  finishReason?: string | null;
  success: boolean;
  errorCode?: string | null;
  costUsd: number;
}

export interface RunCancelReply {
  ok: boolean;
  runId: string;
  status: string;
}

/** Every bucket of a window in one page (the server caps page size at 1000). */
const ALL = { pageSize: 1000 };

export const usageApi = {
  filters: (client: ApiClient) => client.get<UsageFilters>(API + '/usage/filters'),
  summary: (client: ApiClient, query: Query) => client.get<UsageSummary>(API + '/usage/summary', { query }),
  timeseries: (client: ApiClient, query: Query) =>
    client.get<Page<UsageBucket>>(API + '/usage/timeseries', { query: { ...query, ...ALL } }),
  split: (client: ApiClient, query: Query) =>
    client.get<Page<UsageSeries>>(API + '/usage/timeseries/split', { query: { ...query, ...ALL } }),
  breakdown: (client: ApiClient, query: Query) =>
    client.get<Page<UsageBreakdownRow>>(API + '/usage/breakdown', { query: { ...query, ...ALL } }),
  errors: (client: ApiClient, query: Query) =>
    client.get<Page<UsageErrorCount>>(API + '/usage/errors', { query: { ...query, ...ALL } }),
  heatmap: (client: ApiClient, query: Query) => client.get<UsageHeatmap>(API + '/usage/heatmap', { query }),
  events: (client: ApiClient, query: Query) => client.get<Page<UsageEvent>>(API + '/usage/events', { query }),
  removeEvent: (client: ApiClient, id: number) =>
    client.delete<DeletedCountResponse>(API + '/usage/events/' + seg(String(id))),
  removeEvents: (client: ApiClient, query: Query) =>
    client.request<DeletedCountResponse>(API + '/usage/events', { method: 'DELETE', query }),
};

export const runControlApi = {
  cancel: (client: ApiClient, runId: string) => client.post<RunCancelReply>(API + '/runs/' + seg(runId) + '/cancel'),
};
