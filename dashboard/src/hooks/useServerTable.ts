import { useCallback, useEffect, useRef, useState } from 'react';
import type { ServerPaging } from '../components/DataTable';
import type { Page, PageQuery } from '../types';
import { useTableQuery, type TableQuery } from './useTableQuery';

export interface ServerTable<T> {
  table: TableQuery;
  data: Page<T> | null;
  setData: (update: (current: Page<T> | null) => Page<T> | null) => void;
  loading: boolean;
  error: unknown;
  reload: () => Promise<void>;
  /** DataTable paging with server sort passthrough. */
  paging: ServerPaging;
}

/**
 * A server-paged, server-sorted, server-filtered list whose state lives in the URL (`useTableQuery`). `fetchPage` gets
 * the full list query and is re-run when it changes; out-of-order responses are dropped.
 */
export function useServerTable<T>(
  tableId: string,
  filters: string[],
  fetchPage: (query: PageQuery & Record<string, unknown>) => Promise<Page<T>>,
  options?: { prefix?: string },
): ServerTable<T> {
  const table = useTableQuery(tableId, { filters, prefix: options?.prefix });
  const [data, setData] = useState<Page<T> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<unknown>(null);
  const generation = useRef(0);
  const fetchRef = useRef(fetchPage);
  fetchRef.current = fetchPage;
  const query = table.query;

  const reload = useCallback(async () => {
    const mine = ++generation.current;
    setLoading(true);
    setError(null);
    try {
      const result = await fetchRef.current(query);
      if (mine === generation.current) setData(result);
    } catch (e) {
      if (mine === generation.current) setError(e);
    } finally {
      if (mine === generation.current) setLoading(false);
    }
  }, [query]);

  useEffect(() => {
    void reload();
  }, [reload]);

  return {
    table,
    data,
    setData,
    loading,
    error,
    reload,
    paging: {
      pageNumber: table.pageNumber,
      pageSize: table.pageSize,
      totalCount: data?.totalCount ?? 0,
      onPageChange: table.setPage,
      onPageSizeChange: table.setPageSize,
      sortBy: table.sortBy,
      sortDir: table.sortDir,
      onSortChange: table.setSort,
    },
  };
}
