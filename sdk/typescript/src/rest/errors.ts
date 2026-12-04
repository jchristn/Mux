import type { ErrorResponse, FieldError } from "./generated/index.ts";

/**
 * A failed call to the mux REST API: a non-2xx answer carrying the server's `ErrorResponse`, or a transport failure
 * (status 0, code `NetworkError`) when no answer arrived. Clients localize by {@link ApiError.code}; the English
 * {@link ApiError.message} is for logs.
 */
export class ApiError extends Error {
  /** HTTP status, or 0 when the request never got an answer. */
  readonly status: number;
  /** Stable PascalCase code, for example `NotFound`, `ValidationFailed`, `Unauthorized`, or `NetworkError`. */
  readonly code: string;
  /** The server's request id (also its `X-Request-Id` header), when known. */
  readonly requestId: string | undefined;
  /** Per-field validation errors; empty when there are none. */
  readonly errors: FieldError[];
  /** The field the error is about, when there is one. */
  readonly field: string | undefined;
  /** A finer-grained stable code, when the server gave one (for example `WorktreeHasWork`). */
  readonly detailCode: string | undefined;
  /** Seconds to wait before retrying, on a 429. */
  readonly retryAfterSeconds: number | undefined;
  /** The parsed error body, when the answer carried one. */
  readonly body: ErrorResponse | undefined;

  /** Build from an answer's status and parsed body (either may be partial). */
  constructor(status: number, body: Partial<ErrorResponse> | undefined, requestId?: string, cause?: unknown) {
    super(body?.message || (status === 0 ? "The mux server could not be reached." : "The mux server answered HTTP " + status + "."), cause === undefined ? undefined : { cause });
    this.name = "ApiError";
    this.status = status;
    this.code = body?.code || (status === 0 ? "NetworkError" : codeForStatus(status));
    this.requestId = body?.requestId || requestId || undefined;
    this.errors = body?.errors ?? [];
    this.field = body?.field ?? undefined;
    this.detailCode = body?.detailCode ?? undefined;
    this.retryAfterSeconds = body?.retryAfterSeconds ?? undefined;
    this.body = body && typeof body.code === "string" ? (body as ErrorResponse) : undefined;
  }

  /** True for a 404 `NotFound`. */
  get isNotFound(): boolean {
    return this.status === 404;
  }

  /** True for a 401 `Unauthorized`: the key or session is missing or wrong. */
  get isUnauthorized(): boolean {
    return this.status === 401;
  }
}

function codeForStatus(status: number): string {
  switch (status) {
    case 400: return "BadRequest";
    case 401: return "Unauthorized";
    case 403: return "Forbidden";
    case 404: return "NotFound";
    case 409: return "Conflict";
    case 413: return "PayloadTooLarge";
    case 429: return "TooManyRequests";
    default: return status >= 500 ? "InternalError" : "HttpError";
  }
}
