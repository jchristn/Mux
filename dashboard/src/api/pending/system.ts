/**
 * Typed REST calls for the System page group (Settings, Mux Cloud, web search, palettes, API Explorer) that core.ts
 * does not cover. Search provider replacement sends `If-Match` with the revision last read, so a stale edit answers
 * 412 instead of overwriting another client's change.
 */
import type { ApiClient } from '../client';
import type { SearchProviderDto } from '../types';

const API = '/v3.0/api';
const seg = (value: string) => encodeURIComponent(value);

/** The fields a search provider form sends; `apiKey` blank or null keeps the stored key. */
export interface SearchProviderInput {
  name: string;
  providerType: string;
  endpoint: string;
  apiKey: string | null;
  enabled: boolean;
  /** Sent on every write: the server's replace treats a missing value as false. */
  isDefault: boolean;
  timeoutMs: number;
}

export const searchProvidersApi = {
  create: (client: ApiClient, input: SearchProviderInput) =>
    client.post<SearchProviderDto>(API + '/search/providers', input),
  replace: (client: ApiClient, id: string, input: SearchProviderInput, revision?: string | null) =>
    client.put<SearchProviderDto>(API + '/search/providers/' + seg(id), input, {
      headers: revision ? { 'If-Match': '"' + revision + '"' } : undefined,
    }),
};
