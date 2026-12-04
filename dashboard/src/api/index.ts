/**
 * The dashboard's one API client and every typed call it makes. Pages import named methods from here; nothing else
 * builds URLs or calls fetch (except the API Explorer's raw requests and the chat stream, through `api.send`).
 */
import { relayBase } from '../lib/basePath';
import { ApiClient } from './client';

export { ApiClient } from './client';
export type { RawResult } from './client';
export { ApiError, ClientErrorCodes } from './ApiError';
export * from './pending';
export type * from './types';

/** The shared client: same origin, under the relay prefix when the page is relayed. Cookie authentication. */
export const api = new ApiClient({ baseUrl: typeof document === 'undefined' ? '' : relayBase() });
