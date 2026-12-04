/**
 * A failed mux request. `code` is the stable error code from the `ErrorResponse` body
 * (`{ "code", "message", "requestId", ... }`), which clients localize; `message` is the server's English text, shown only
 * when no translation exists. `requestId` (also the `X-Request-Id` header) lets a user quote the failure to support.
 */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly retryAfterSeconds: number | null;
  readonly body: unknown;
  readonly requestId: string | null;

  constructor(
    status: number,
    code: string,
    message: string,
    retryAfterSeconds: number | null = null,
    body: unknown = null,
    requestId: string | null = null,
  ) {
    super(message || code);
    this.name = 'ApiError';
    this.status = status;
    this.code = code;
    this.retryAfterSeconds = retryAfterSeconds;
    this.body = body;
    this.requestId = requestId;
  }

  /** The request field the error is about (`ErrorResponse.field`), or null. */
  get field(): string | null {
    const value = (this.body as { field?: unknown } | null)?.field;
    return typeof value === 'string' ? value : null;
  }

  /** The finer-grained stable code (`ErrorResponse.detailCode`), or null. */
  get detailCode(): string | null {
    const value = (this.body as { detailCode?: unknown } | null)?.detailCode;
    return typeof value === 'string' ? value : null;
  }

  /** True for network failures (no HTTP response at all). */
  get isNetwork(): boolean {
    return this.status === 0;
  }
}

/** Codes the client produces itself, without a server response. */
export const ClientErrorCodes = {
  Network: 'NetworkError',
  InvalidJson: 'InvalidJson',
  Aborted: 'Aborted',
} as const;
