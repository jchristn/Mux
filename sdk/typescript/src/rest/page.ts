/** One page of a collection, as every `/v3.0` list route returns it. */
export interface Page<T> {
  /** The records on this page. */
  items: T[];
  /** One-based page number. */
  pageNumber: number;
  /** Page size (1 to 1000, default 25). */
  pageSize: number;
  /** Records matching the filters across all pages. */
  totalCount: number;
  /** Pages at this page size. */
  totalPages: number;
}

/** The query every list route accepts (routes add their own filters). */
export interface ListQuery {
  /** One-based page number (default 1). */
  pageNumber?: number;
  /** Page size, 1 to 1000 (default 25). */
  pageSize?: number;
  /** A sort field the route registers. */
  sortBy?: string;
  /** `asc` (default) or `desc`. */
  sortDir?: "asc" | "desc";
  /** Case-insensitive text search. */
  q?: string;
}

/**
 * Walk every page of a list: call `fetchPage` with page numbers 1, 2, ... until the last page, yielding each record.
 * Use a large `pageSize` in the call to make fewer requests.
 */
export async function* paginate<T>(fetchPage: (pageNumber: number) => Promise<Page<T>>): AsyncGenerator<T, void, undefined> {
  for (let pageNumber = 1; ; pageNumber++) {
    const page = await fetchPage(pageNumber);
    for (const item of page.items) yield item;
    if (page.items.length === 0 || pageNumber >= page.totalPages) return;
  }
}

/** Every record of a list, gathered with {@link paginate}. */
export async function collectAll<T>(fetchPage: (pageNumber: number) => Promise<Page<T>>): Promise<T[]> {
  const all: T[] = [];
  for await (const item of paginate(fetchPage)) all.push(item);
  return all;
}
