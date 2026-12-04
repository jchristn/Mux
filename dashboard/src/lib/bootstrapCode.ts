/**
 * Take a one-time bootstrap code from the URL fragment (`#code=...`) and remove it from the address bar at once, so
 * it never lands in history, bookmarks, or a shared link. Other fragment parts are kept. Returns null when absent.
 */
export function takeBootstrapCode(
  loc: Pick<Location, 'hash' | 'pathname' | 'search'>,
  hist: Pick<History, 'replaceState'> | null,
): string | null {
  const parts = (loc.hash || '').replace(/^#/, '').split('&');
  const keep: string[] = [];
  let code: string | null = null;
  for (const part of parts) {
    if (part.startsWith('code=')) {
      try {
        code = decodeURIComponent(part.slice(5)) || null;
      } catch {
        code = null;
      }
    } else if (part) keep.push(part);
  }
  if (code !== null && hist) {
    try {
      hist.replaceState(null, '', loc.pathname + loc.search + (keep.length ? '#' + keep.join('&') : ''));
    } catch {
      // The code is used either way.
    }
  }
  return code;
}
