/** Placeholder the generated snippets use for the API key; a shell or program cannot use the page's session cookie. */
export const API_KEY_PLACEHOLDER = 'YOUR_API_KEY';

/**
 * The base URL the generated snippets call. A direct page uses its own origin, with the loopback host name written
 * as `127.0.0.1`; a relayed page (Mux Cloud) points at this machine's own listener, since a snippet runs on the machine
 * with its API key, not through the relay.
 */
export function snippetBase(origin: string, relayed: boolean, restPort: number | null, ssl: boolean): string {
  if (relayed) return (ssl ? 'https' : 'http') + '://127.0.0.1:' + (restPort ?? 8710);
  try {
    const url = new URL(origin);
    if (url.hostname === 'localhost') url.hostname = '127.0.0.1'; // check-source: allow-localhost (rewrites the name to the address)
    return url.origin;
  } catch {
    return origin;
  }
}

/** The headers a snippet sends: the bearer key, JSON content type when there is a body, then the user's headers. */
export function snippetHeaders(user: Record<string, string>, hasBody: boolean): Record<string, string> {
  return {
    Authorization: 'Bearer ' + API_KEY_PLACEHOLDER,
    ...(hasBody ? { 'Content-Type': 'application/json' } : {}),
    ...user,
  };
}
