import { ApiError } from "./errors.ts";

/** The default address of `mux serve`: loopback, port 8710. */
export const DEFAULT_BASE_URL = "http://127.0.0.1:8710";

/** A value, or a function returning it now or later (for keys and headers that rotate). */
export type Provider<T> = T | (() => T | Promise<T>);

/** The `fetch` signature the transport needs; the global one in browsers, React Native, and Node 18+. */
export type FetchLike = (input: string, init: RequestInit) => Promise<Response>;

/** How to reach and authenticate to one mux server. */
export interface MuxHttpOptions {
  /**
   * Server origin plus any path prefix, without `/v3.0`. Defaults to {@link DEFAULT_BASE_URL}. Behind the Mux Cloud
   * relay this is the relay's machine prefix, for example `https://cloud.example/relay/m/mch_1`.
   */
  baseUrl?: string;
  /**
   * The server's API key, sent as `Authorization: Bearer <key>`. Omit it in a browser signed in with the dashboard
   * session cookie (see {@link credentials}).
   */
  apiKey?: Provider<string | undefined>;
  /** Extra headers on every request (for example a relay's own authorization). */
  headers?: Provider<Record<string, string> | undefined>;
  /** `fetch` credentials mode; `include` sends the dashboard session cookie cross-origin. Default: the platform's. */
  credentials?: RequestCredentials;
  /** The `fetch` implementation. Default: the global `fetch`. */
  fetch?: FetchLike;
}

/**
 * A request body: every field optional at every depth, because the server fills defaults for what a create, replace,
 * or patch leaves out (and nested records such as chat messages need only the fields that matter).
 */
export type RequestBody<T> = T extends (infer U)[] ? RequestBody<U>[] : T extends object ? { [K in keyof T]?: RequestBody<T[K]> } : T;

/** Per-call options. */
export interface RequestOptions {
  /** Abort the call. */
  signal?: AbortSignal;
  /** Extra headers for this call only. */
  headers?: Record<string, string>;
}

/** One request, as the generated operations describe it. */
export interface RequestSpec {
  /** HTTP method. */
  method: string;
  /** Path below the base URL, starting with `/v3.0/`; path parameters already encoded. */
  path: string;
  /** Query parameters; `undefined` and `null` values are skipped, dates sent as ISO 8601. */
  query?: object;
  /** JSON body. */
  body?: unknown;
  /** A body sent exactly as given instead of {@link body} (`Content-Type: application/json` unless a header says otherwise). */
  bodyText?: string;
  /** How to read a 2xx answer: parsed JSON (default), text, raw `Response`, or nothing. */
  responseKind?: "json" | "text" | "none" | "response";
  /** The `Accept` header. Default `application/json`. */
  accept?: string;
}

/**
 * The transport under every generated operation: builds the URL, adds authentication, sends JSON, and turns a non-2xx
 * answer into an {@link ApiError}. Uses only `fetch`, so it runs in browsers, React Native, and Node.
 */
export class MuxHttp {
  /** The base URL with no trailing slash. */
  readonly baseUrl: string;
  private readonly options: MuxHttpOptions;
  private readonly fetchImpl: FetchLike;

  /** Bind to one server. */
  constructor(options: MuxHttpOptions = {}) {
    this.options = options;
    this.baseUrl = (options.baseUrl || DEFAULT_BASE_URL).replace(/\/+$/, "");
    const impl = options.fetch ?? (typeof fetch === "function" ? fetch.bind(globalThis) : undefined);
    if (!impl) throw new Error("No fetch implementation: pass options.fetch.");
    this.fetchImpl = impl;
  }

  /** The full URL of a path, with a query string built from {@link RequestSpec.query}. */
  url(path: string, query?: object): string {
    return this.baseUrl + path + queryString(query);
  }

  /** The current API key, when one is configured. */
  async apiKey(): Promise<string | undefined> {
    return await resolve(this.options.apiKey);
  }

  /** The headers every request carries: authentication and the configured extras. */
  async authHeaders(): Promise<Record<string, string>> {
    const headers: Record<string, string> = { ...((await resolve(this.options.headers)) ?? {}) };
    const key = await this.apiKey();
    if (key) headers["Authorization"] = "Bearer " + key;
    return headers;
  }

  /** Send a request and read the answer as {@link RequestSpec.responseKind} says. */
  async request<T>(spec: RequestSpec, options?: RequestOptions): Promise<T> {
    const response = await this.send(spec, options);
    switch (spec.responseKind ?? "json") {
      case "none":
        await response.text().catch(() => "");
        return undefined as T;
      case "text":
        return (await response.text()) as T;
      case "response":
        return response as T;
      default: {
        const text = await response.text();
        return (text.length > 0 ? JSON.parse(text) : undefined) as T;
      }
    }
  }

  /** Send a request and return the 2xx `Response` unread; a non-2xx answer throws {@link ApiError}. */
  async send(spec: RequestSpec, options?: RequestOptions): Promise<Response> {
    const response = await this.sendUnchecked(spec, options);
    if (!response.ok) throw await errorFrom(response);
    return response;
  }

  /**
   * Send a request and return the `Response` unread whatever its status, for callers that show raw answers (an API
   * explorer). Only a transport failure throws
   * ({@link ApiError} with status 0, or the abort error when `options.signal` fired).
   */
  async sendUnchecked(spec: RequestSpec, options?: RequestOptions): Promise<Response> {
    const headers: Record<string, string> = { Accept: spec.accept ?? "application/json", ...(await this.authHeaders()), ...(options?.headers ?? {}) };
    const init: RequestInit = { method: spec.method, headers };
    if (spec.bodyText !== undefined) {
      headers["Content-Type"] = headers["Content-Type"] ?? "application/json";
      init.body = spec.bodyText;
    } else if (spec.body !== undefined) {
      headers["Content-Type"] = "application/json";
      init.body = JSON.stringify(spec.body);
    }
    if (options?.signal) init.signal = options.signal;
    if (this.options.credentials) init.credentials = this.options.credentials;
    let response: Response;
    try {
      response = await this.fetchImpl(this.url(spec.path, spec.query), init);
    } catch (err) {
      if (isAbort(err)) throw err;
      throw new ApiError(0, undefined, undefined, err);
    }
    return response;
  }
}

/** Read a non-2xx answer into an {@link ApiError}. */
export async function errorFrom(response: Response): Promise<ApiError> {
  const requestId = response.headers.get("X-Request-Id") ?? undefined;
  let body: Record<string, unknown> | undefined;
  try {
    const text = await response.text();
    const parsed: unknown = text.length > 0 ? JSON.parse(text) : undefined;
    if (parsed && typeof parsed === "object") body = parsed as Record<string, unknown>;
  } catch {
    body = undefined;
  }
  const retryAfter = response.headers.get("Retry-After");
  if (retryAfter && /^\d+$/.test(retryAfter) && typeof body?.retryAfterSeconds !== "number") {
    body = { ...(body ?? {}), retryAfterSeconds: Number(retryAfter) };
  }
  return new ApiError(response.status, body, requestId);
}

/** `?a=1&b=x` for the defined values of an object; dates become ISO 8601, arrays repeat the key. */
export function queryString(query?: object): string {
  if (!query) return "";
  const parts: string[] = [];
  for (const [key, value] of Object.entries(query)) {
    if (value === undefined || value === null || value === "") continue;
    const values: unknown[] = Array.isArray(value) ? value : [value];
    for (const v of values) {
      const text = v instanceof Date ? v.toISOString() : String(v);
      parts.push(encodeURIComponent(key) + "=" + encodeURIComponent(text));
    }
  }
  return parts.length > 0 ? "?" + parts.join("&") : "";
}

async function resolve<T>(provider: Provider<T> | undefined): Promise<T | undefined> {
  if (typeof provider === "function") return await (provider as () => T | Promise<T>)();
  return provider;
}

function isAbort(err: unknown): boolean {
  return typeof err === "object" && err !== null && (err as { name?: string }).name === "AbortError";
}
