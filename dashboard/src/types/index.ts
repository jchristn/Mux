/** A page of a list route (`REST_API.md` "Conventions"): every collection answers in this shape. */
export interface Page<T> {
  items: T[];
  pageNumber: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

/** Paging, sort, and search parameters every list route accepts. */
export interface PageQuery {
  pageNumber?: number;
  pageSize?: number;
  sortBy?: string;
  sortDir?: 'asc' | 'desc';
  /** Case-insensitive search over the route's search fields. */
  q?: string;
  fromUtc?: string;
  toUtc?: string;
}

/** One entry of `ErrorResponse.errors`. */
export interface FieldErrorBody {
  field: string;
  code: string;
  message: string;
  args?: Record<string, string>;
}

/** A per-field settings error from `PATCH /v3.0/api/settings`. */
export type SettingsFieldError = FieldErrorBody;

export type { SettingsFieldInfo } from '../api/types';
