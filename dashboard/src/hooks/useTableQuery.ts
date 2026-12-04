import { useCallback, useEffect, useMemo, useState } from 'react';
import { useSearchParams } from 'react-router';
import { toListQuery } from '../lib/listQuery';
import type { PageQuery } from '../types';
import { useDebounced } from './useDebounced';
import { usePersistentState } from './usePersistentState';

export interface TableQueryOptions {
  /** Filter names, used both as URL search parameters and as API query parameters. */
  filters: string[];
  /** Prefix for the URL parameters, for a second table on the same page. Default none. */
  prefix?: string;
}

export interface TableQuery {
  pageNumber: number;
  pageSize: number;
  sortBy: string | null;
  sortDir: 'asc' | 'desc' | null;
  /** Current filter values from the URL ('' when unset). */
  filters: Record<string, string>;
  setFilter: (name: string, value: string) => void;
  clearFilters: () => void;
  setPage: (page: number) => void;
  setPageSize: (size: number) => void;
  /** Sort by a server field, or clear the sort (server default order) with null. */
  setSort: (sortBy: string | null, sortDir?: 'asc' | 'desc') => void;
  /** Whether any filter is set. */
  filtered: boolean;
  /** The list query for the API, debounced so typing in a filter does not send a request per key. */
  query: PageQuery & Record<string, unknown>;
  /** A stable string for the debounced query, for effect dependencies. */
  key: string;
}

/**
 * Table state kept in the URL (DASHBOARD_STYLE_AND_USABILITY.md "Backend Filtering and Sorting"): page, sort, and
 * filters are search parameters, so a filtered view survives reload and can be shared as a link; the page size is
 * remembered per table. A filter or sort change returns to page 1.
 */
export function useTableQuery(tableId: string, options: TableQueryOptions): TableQuery {
  const [params, setParams] = useSearchParams();
  const [pageSize, storePageSize] = usePersistentState('mux.dashboard.table.' + tableId + '.pageSize', 25);
  const p = options.prefix ?? '';
  const names = options.filters;

  const pageNumber = Math.max(1, Number(params.get(p + 'page')) || 1);
  const sortParam = params.get(p + 'sort') ?? '';
  const [sortField, sortDirection] = sortParam.split(':');
  const sortBy = sortField || null;
  const sortDir = sortBy ? (sortDirection === 'desc' ? 'desc' : 'asc') : null;
  const filterKey = names.map((n) => params.get(p + n) ?? '').join('\u0000');
  const fromUrl = useMemo(() => {
    const values = filterKey.split('\u0000');
    return Object.fromEntries(names.map((n, i) => [n, values[i] ?? '']));
    // names is a constant list per page
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [filterKey]);
  // Inputs follow local state at once (a URL update is a navigation and lands a moment later); the URL wins when it
  // changes on its own (back and forward, a shared link).
  const [filters, setFilters] = useState<Record<string, string>>(fromUrl);
  useEffect(() => setFilters(fromUrl), [fromUrl]);

  const update = useCallback(
    (change: (next: URLSearchParams) => void) => {
      setParams(
        (current) => {
          const next = new URLSearchParams(current);
          change(next);
          return next;
        },
        { replace: true },
      );
    },
    [setParams],
  );

  const setFilter = useCallback(
    (name: string, value: string) => {
      setFilters((current) => ({ ...current, [name]: value }));
      update((next) => {
        if (value) next.set(p + name, value);
        else next.delete(p + name);
        next.delete(p + 'page');
      });
    },
    [update, p],
  );
  const clearFilters = useCallback(
    () => {
      setFilters(Object.fromEntries(names.map((n) => [n, ''])));
      update((next) => {
        for (const n of names) next.delete(p + n);
        next.delete(p + 'page');
      });
    },
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [update, p],
  );
  const setPage = useCallback(
    (page: number) =>
      update((next) => {
        if (page > 1) next.set(p + 'page', String(page));
        else next.delete(p + 'page');
      }),
    [update, p],
  );
  const setPageSize = useCallback(
    (size: number) => {
      storePageSize(size);
      update((next) => next.delete(p + 'page'));
    },
    [storePageSize, update, p],
  );
  const setSort = useCallback(
    (by: string | null, dir: 'asc' | 'desc' = 'asc') =>
      update((next) => {
        if (by) next.set(p + 'sort', by + ':' + dir);
        else next.delete(p + 'sort');
        next.delete(p + 'page');
      }),
    [update, p],
  );

  const immediate = JSON.stringify(toListQuery({ pageNumber, pageSize, sortBy, sortDir, filters }));
  const key = useDebounced(immediate, 250);
  const query = useMemo(() => JSON.parse(key) as PageQuery & Record<string, unknown>, [key]);

  return {
    pageNumber,
    pageSize,
    sortBy,
    sortDir,
    filters,
    setFilter,
    clearFilters,
    setPage,
    setPageSize,
    setSort,
    filtered: Object.values(filters).some(Boolean),
    query,
    key,
  };
}
