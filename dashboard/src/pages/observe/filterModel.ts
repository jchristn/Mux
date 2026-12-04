/**
 * Pure filter logic for the Request history and Audit pages: URL filter values (strings) to API query parameters,
 * and local `datetime-local` values to and from ISO 8601 UTC. Shared with tests.
 */
import { localInputToUtc } from '../../lib/listQuery';

/** URL filter names of the Request history table. `status` accepts `500`, `5xx`, or `400-499`. */
export const REQUEST_FILTERS = [
  'method',
  'status',
  'failed',
  'pathContains',
  'requestId',
  'isRelayed',
  'minDurationMs',
  'maxDurationMs',
  'fromUtc',
  'toUtc',
];

/** URL filter names of the Audit table. */
export const AUDIT_FILTERS = ['eventType', 'result', 'sourceIp', 'requestId', 'isRelayed', 'fromUtc', 'toUtc'];

export const METHODS = ['GET', 'POST', 'PUT', 'PATCH', 'DELETE', 'HEAD', 'OPTIONS'];

type Filters = Record<string, string>;
type Query = Record<string, string | number | boolean | undefined>;

/** A status filter as the API's statusCode or statusMin/statusMax; null when the text is not a status. */
export function parseStatus(text: string): { statusCode?: number; statusMin?: number; statusMax?: number } | null {
  const value = text.trim().toLowerCase();
  if (!value) return {};
  if (/^[1-5]\d\d$/.test(value)) return { statusCode: Number(value) };
  const klass = /^([1-5])xx$/.exec(value);
  if (klass) return { statusMin: Number(klass[1]) * 100, statusMax: Number(klass[1]) * 100 + 99 };
  const range = /^([1-5]\d\d)\s*-\s*([1-5]\d\d)$/.exec(value);
  if (range && Number(range[1]) <= Number(range[2]))
    return { statusMin: Number(range[1]), statusMax: Number(range[2]) };
  return null;
}

/** A URL time filter (ISO UTC from a link, or a datetime-local value typed here) as ISO UTC. */
export function timeFilter(value: string | undefined): string | undefined {
  if (!value) return undefined;
  return value.endsWith('Z') ? value : localInputToUtc(value);
}

/** An ISO UTC time as a `datetime-local` input value in local time; '' when empty or invalid. */
export function toLocalInput(value: string | null | undefined): string {
  if (!value) return '';
  if (!value.endsWith('Z')) return value;
  const d = new Date(value);
  if (Number.isNaN(d.getTime())) return '';
  const pad = (n: number) => String(n).padStart(2, '0');
  return (
    d.getFullYear() +
    '-' +
    pad(d.getMonth() + 1) +
    '-' +
    pad(d.getDate()) +
    'T' +
    pad(d.getHours()) +
    ':' +
    pad(d.getMinutes())
  );
}

const flag = (value: string | undefined) => (value === 'true' ? true : value === 'false' ? false : undefined);
const whole = (value: string | undefined) => (value && /^\d+$/.test(value.trim()) ? Number(value.trim()) : undefined);
const text = (value: string | undefined) => (value && value.trim() ? value.trim() : undefined);

function clean(query: Query): Query {
  return Object.fromEntries(Object.entries(query).filter(([, v]) => v !== undefined));
}

/** Request history filters as API parameters (shared by list, summary, and delete-matching). */
export function requestFilterQuery(f: Filters): Query {
  const status = parseStatus(f.status ?? '') ?? {};
  return clean({
    method: text(f.method),
    ...status,
    failed: flag(f.failed),
    pathContains: text(f.pathContains),
    requestId: text(f.requestId),
    isRelayed: flag(f.isRelayed),
    minDurationMs: whole(f.minDurationMs),
    maxDurationMs: whole(f.maxDurationMs),
    fromUtc: timeFilter(f.fromUtc),
    toUtc: timeFilter(f.toUtc),
  });
}

/** Audit filters as API parameters. `eventType` is exact, or a prefix when it ends with a dot. */
export function auditFilterQuery(f: Filters): Query {
  return clean({
    eventType: text(f.eventType),
    result: text(f.result),
    sourceIp: text(f.sourceIp),
    requestId: text(f.requestId),
    isRelayed: flag(f.isRelayed),
    fromUtc: timeFilter(f.fromUtc),
    toUtc: timeFilter(f.toUtc),
  });
}

/** Whether any filter narrows the set (delete-matching without one would delete everything). */
export function hasFilter(query: Query): boolean {
  return Object.keys(query).length > 0;
}

/** Paging and sort keys of a table query, kept when filters are rewritten. */
export function pagingOf(query: Record<string, unknown>): Query {
  const out: Query = {};
  for (const key of ['pageNumber', 'pageSize', 'sortBy', 'sortDir']) {
    const value = query[key];
    if (typeof value === 'string' || typeof value === 'number') out[key] = value;
  }
  return out;
}

/** The filter values of a table query as strings (the debounced copy of the URL filters). */
export function filterValues(query: Record<string, unknown>, names: string[]): Record<string, string> {
  const out: Record<string, string> = {};
  for (const name of names) {
    const value = query[name];
    if (typeof value === 'string' || typeof value === 'number' || typeof value === 'boolean') out[name] = String(value);
  }
  return out;
}
