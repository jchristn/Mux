import type { PageQuery } from '../types';

/** Table state that becomes list query parameters (REST_API.md "Lists"). */
export interface TableQueryState {
  pageNumber: number;
  pageSize: number;
  sortBy?: string | null;
  sortDir?: 'asc' | 'desc' | null;
  /** Filter values by query parameter name; empty values are dropped. */
  filters?: Record<string, string | number | boolean | null | undefined>;
}

/** A datetime-local input value (local wall time) as ISO 8601 UTC, or undefined when empty or invalid. */
export function localInputToUtc(value: string | null | undefined): string | undefined {
  if (!value) return undefined;
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? undefined : date.toISOString();
}

/**
 * Build the query for a list route: paging, sort (only when set), and every non-empty filter. Keys named `fromUtc` or
 * `toUtc` whose value looks like a datetime-local input are converted to UTC.
 */
export function toListQuery(state: TableQueryState): PageQuery & Record<string, unknown> {
  const query: PageQuery & Record<string, unknown> = { pageNumber: state.pageNumber, pageSize: state.pageSize };
  if (state.sortBy) {
    query.sortBy = state.sortBy;
    query.sortDir = state.sortDir ?? 'asc';
  }
  for (const [key, value] of Object.entries(state.filters ?? {})) {
    if (value === undefined || value === null || value === '') continue;
    if ((key === 'fromUtc' || key === 'toUtc') && typeof value === 'string' && !value.endsWith('Z')) {
      const utc = localInputToUtc(value);
      if (utc) query[key] = utc;
      continue;
    }
    query[key] = value;
  }
  return query;
}
