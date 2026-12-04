/**
 * The dashboard's one REST client: `@mux/sdk`'s typed `/v3.0` client, bound to this page's server. Pages call its
 * operation groups (`mux.endpoints.listEndpoints(...)`) and import wire types from here; nothing else builds API URLs
 * or calls fetch. Signed in with the dashboard session cookie (`POST /v3.0/api/session`); behind the Mux Cloud relay
 * the machine's forwarder authenticates instead.
 */
import { MuxClient, type FetchLike, type RequestOptions } from '@mux/sdk/rest';
import { relayBase } from '../lib/basePath';

export { ApiError, MuxSocket as SdkSocket } from '@mux/sdk/rest';
export type { Page } from '@mux/sdk/rest';
export type * from './types';

/** Hooks the app sets once it starts: the UI locale and what to do when the session ends. */
export interface ClientHooks {
  /** The value for `Accept-Language`, for example the active UI locale. */
  getLocale?: () => string | null;
  /** Called when a call answers 401 (the session expired or the server restarted), except the sign-in routes. */
  onUnauthorized?: () => void;
}

const hooks: ClientHooks = {};

/** Set or replace the client hooks. */
export function configureClient(next: ClientHooks): void {
  Object.assign(hooks, next);
}

/** Routes that answer 401 as part of signing in, which must not end the session again. */
const SIGN_IN_ROUTES = /\/v3\.0\/api\/(session|health)(\?|$)/;

const dashboardFetch: FetchLike = async (input, init) => {
  const response = await fetch(input, init);
  if (response.status === 401 && !SIGN_IN_ROUTES.test(input)) hooks.onUnauthorized?.();
  return response;
};

/** This page's server: same origin, under the relay prefix when the page is relayed. */
function pageServer(): string | undefined {
  return typeof window === 'undefined' ? undefined : window.location.origin + relayBase();
}

/** The shared client. */
export const mux = new MuxClient({
  baseUrl: pageServer(),
  credentials: 'include',
  headers: () => {
    const locale = hooks.getLocale?.();
    return locale ? { 'Accept-Language': locale } : undefined;
  },
  fetch: dashboardFetch,
});

/** Call options that send `If-Match` with a record's revision, so a write over a newer change answers 412. */
export function ifMatch(revision?: string | null): RequestOptions | undefined {
  return revision ? { headers: { 'If-Match': '"' + revision + '"' } } : undefined;
}

/** Every bucket or row of a usage window in one page (the server caps page size at 1000). */
export const ALL_ROWS = { pageSize: 1000 } as const;
