/**
 * Where the dashboard runs. The server writes the Mux Cloud relay prefix (`/m/{machineId}`, empty for a direct page)
 * into `<meta name="mux-base-path">` and a matching `<base href>`, so one build works directly and through the relay.
 * Every API and WebSocket URL is built under `relayBase()`, and the router runs under `routerBase()`.
 */
const SAFE = /^(\/[A-Za-z0-9._~-]+)*$/;

/** The relay prefix from the page, or '' for a direct page. Unsafe values read as ''. */
export function relayBase(doc: Document = document): string {
  const value = doc.querySelector('meta[name="mux-base-path"]')?.getAttribute('content') ?? '';
  return SAFE.test(value) ? value.replace(/\/+$/, '') : '';
}

/**
 * The router basename: `<relay>/dashboard` when the page is served under it (production), or '' (the Vite dev
 * server, which serves the app at the root).
 */
export function routerBase(pathname: string = window.location.pathname, doc: Document = document): string {
  const base = relayBase(doc) + '/dashboard';
  return pathname === base || pathname.startsWith(base + '/') ? base : '';
}

/** The origin plus relay prefix a user would type to reach this server (shown and copied in the topbar). */
export function serverUrl(loc: Location = window.location, doc: Document = document): string {
  return loc.origin + relayBase(doc);
}
