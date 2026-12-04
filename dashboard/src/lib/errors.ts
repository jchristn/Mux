import { ApiError } from '../api/ApiError';
import type { FieldErrorBody } from '../types';

/** Error codes the catalog translates under `errors.<code>`. Anything else falls back to `errors.generic`. */
export const KNOWN_ERROR_CODES = [
  'BadRequest',
  'ValidationFailed',
  'PreconditionFailed',
  'UpstreamError',
  'ProtectedRecord',
  'Unavailable',
  'InvalidHost',
  'Unauthorized',
  'Forbidden',
  'OriginNotAllowed',
  'NotFound',
  'Conflict',
  'SettingsNotWritable',
  'RestartUnavailable',
  'BodyTooLarge',
  'TooManyAttempts',
  'ClientUpgradeRequired',
  'InternalServerError',
  'NetworkError',
  'InvalidJson',
  'Aborted',
] as const;

export type KnownErrorCode = (typeof KNOWN_ERROR_CODES)[number];

/**
 * Finer codes (`ErrorResponse.detailCode` and per-field `errors[].code`) the catalog translates under
 * `errors.detail.<code>`, with the server's `args` as interpolation values.
 */
export const KNOWN_DETAIL_CODES = [
  'Required',
  'Invalid',
  'InvalidTimestamp',
  'InvalidJson',
  'InvalidType',
  'InvalidValue',
  'OutOfRange',
  'Duplicate',
  'UnsupportedSort',
  'UnknownSetting',
  'EnvironmentOverridden',
  'ReadOnly',
] as const;

/** The translation key and interpolation values for an error. */
export interface ErrorText {
  key: string;
  values: Record<string, string | number>;
  /** `errors.detail.<detailCode>` when the server named a known finer code, else null. */
  detailKey: string | null;
  /** The server's own message, for a details line. */
  detail: string;
  /** The server's request id (`X-Request-Id`), for quoting a failure, or null. */
  requestId: string | null;
}

/** A localizable message for one field. */
export interface FieldMessage {
  key: string;
  values: Record<string, string | number>;
  /** The server's English text, shown when the code has no translation. */
  fallback: string;
}

function detailKeyFor(code: string | null | undefined): string | null {
  return code && (KNOWN_DETAIL_CODES as readonly string[]).includes(code) ? 'errors.detail.' + code : null;
}

function isKnownCode(code: string): boolean {
  return (KNOWN_ERROR_CODES as readonly string[]).includes(code);
}

function argsOf(body: unknown): Record<string, string> {
  const args = (body as { args?: unknown } | null)?.args;
  return args && typeof args === 'object' ? (args as Record<string, string>) : {};
}

export function errorText(error: unknown): ErrorText {
  if (error instanceof ApiError) {
    const code = (KNOWN_ERROR_CODES as readonly string[]).includes(error.code) ? error.code : 'generic';
    const values: Record<string, string | number> = { status: error.status, ...argsOf(error.body) };
    if (error.field) values.field = error.field;
    if (error.retryAfterSeconds !== null) values.seconds = error.retryAfterSeconds;
    return {
      key: 'errors.' + code,
      values,
      detailKey: detailKeyFor(error.detailCode),
      detail: error.message,
      requestId: error.requestId,
    };
  }
  return {
    key: 'errors.generic',
    values: { status: 0 },
    detailKey: null,
    detail: error instanceof Error ? error.message : String(error),
    requestId: null,
  };
}

/**
 * Per-field messages from a 400 (`errors[]`, or the top-level `field` and `detailCode`), keyed by field name, for
 * inline validation next to the matching input. Empty for any other error.
 */
export function fieldErrors(error: unknown): Record<string, FieldMessage> {
  const out: Record<string, FieldMessage> = {};
  if (!(error instanceof ApiError) || error.status !== 400) return out;
  const body = error.body as { errors?: FieldErrorBody[] } | null;
  for (const item of body?.errors ?? []) {
    if (!item?.field) continue;
    out[item.field] = {
      key: detailKeyFor(item.code) ?? 'errors.detail.Invalid',
      values: { field: item.field, ...(item.args ?? {}) },
      fallback: item.message,
    };
  }
  if (error.field && !out[error.field]) {
    out[error.field] = {
      // A specific top-level code (`InvalidMfaCode`) says more than the generic "not valid".
      key:
        detailKeyFor(error.detailCode) ??
        (isKnownCode(error.code) && error.code !== 'BadRequest' && error.code !== 'ValidationFailed'
          ? 'errors.' + error.code
          : 'errors.detail.Invalid'),
      values: { field: error.field, ...argsOf(error.body) },
      fallback: error.message,
    };
  }
  return out;
}
