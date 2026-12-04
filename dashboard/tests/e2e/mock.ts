import { readFileSync } from 'node:fs';
import type { Page, Route, WebSocketRoute } from '@playwright/test';

/**
 * A mocked mux server for the Playwright tests: GET routes answer from fixtures/api.json (recorded from a live server
 * by fixtures/capture.mjs), writes succeed and echo their body, the session and ticket routes follow the sign-in
 * state, and the event socket accepts a subscription. A GET with no fixture answers 404 and is listed in `unmocked`,
 * which tests assert is empty so a page never silently renders a failure.
 */
interface Recorded {
  status: number;
  body: unknown;
}

const fixtures = JSON.parse(readFileSync(new URL('./fixtures/api.json', import.meta.url), 'utf8')) as {
  capturedUtc: string;
  routes: Record<string, Recorded>;
};

/** The fixed clock for tests, so relative times and charts match the recording. */
export const now = new Date(fixtures.capturedUtc);

export interface MockOptions {
  /** Signed in when the page loads (default true). */
  authenticated?: boolean;
  /** Extra or replacement answers by "METHOD path" or "path" (GET), checked before the fixtures. */
  overrides?: Record<string, Recorded | ((route: Route) => Promise<void> | void)>;
}

export interface MockHandle {
  /** Every API request, as "METHOD path?query". */
  requests: string[];
  /** GET paths that had no fixture. */
  unmocked: string[];
  /** Push an event frame to every open socket. */
  emit: (frame: Record<string, unknown>) => void;
  /** Sign the mocked session in or out. */
  setAuthenticated: (value: boolean) => void;
}

const json = (route: Route, status: number, body: unknown) =>
  route.fulfill({ status, contentType: 'application/json', body: body === undefined ? '' : JSON.stringify(body) });

/** A fixture by path, or by its list path when the detail record was not recorded. */
export function fixture(path: string): Recorded | undefined {
  return fixtures.routes[path];
}

export async function mockServer(page: Page, options: MockOptions = {}): Promise<MockHandle> {
  let authenticated = options.authenticated ?? true;
  const handle: MockHandle = {
    requests: [],
    unmocked: [],
    emit: () => undefined,
    setAuthenticated: (value) => {
      authenticated = value;
    },
  };
  const sockets: WebSocketRoute[] = [];
  handle.emit = (frame) => sockets.forEach((s) => s.send(JSON.stringify(frame)));

  await page.routeWebSocket(/\/v3\.0\/ws/, (ws) => {
    sockets.push(ws);
    ws.send(JSON.stringify({ type: 'server_connected', timestampUtc: now.toISOString() }));
    ws.onMessage(() => undefined);
  });

  await page.route(/\/(v3\.0\/api|openapi\.json)/, async (route) => {
    const request = route.request();
    const url = new URL(request.url());
    const method = request.method();
    const path = url.pathname.replace(/^.*?(\/v3\.0\/api|\/openapi\.json)/, '$1');
    handle.requests.push(method + ' ' + path + url.search);

    const override = options.overrides?.[method + ' ' + path] ?? (method === 'GET' ? options.overrides?.[path] : undefined);
    if (typeof override === 'function') return override(route);
    if (override) return json(route, override.status, override.body);

    if (path === '/v3.0/api/health') return json(route, 200, fixtures.routes[path]?.body);
    if (path === '/v3.0/api/session') {
      if (method === 'POST') {
        const body = request.postDataJSON() as { apiKey?: string; bootstrapCode?: string };
        if (body.apiKey === 'mux_wrong') return json(route, 401, { code: 'Unauthorized', message: 'Unauthorized.' });
        authenticated = true;
        return json(route, 200, { authenticated: true, scheme: 'session' });
      }
      if (method === 'DELETE') {
        authenticated = false;
        return route.fulfill({ status: 204 });
      }
      return authenticated
        ? json(route, 200, { authenticated: true, scheme: 'session' })
        : json(route, 401, { code: 'Unauthorized', message: 'Authentication required.' });
    }
    if (!authenticated) return json(route, 401, { code: 'Unauthorized', message: 'Authentication required.' });
    if (path === '/v3.0/api/ws-tickets') return json(route, 201, { ticket: 'tkt_test', expiresUtc: now.toISOString() });

    if (method === 'GET') {
      const recorded = fixtures.routes[path];
      if (recorded) return json(route, recorded.status, recorded.body);
      handle.unmocked.push(path);
      return json(route, 404, { code: 'NotFound', message: 'No fixture for ' + path });
    }
    if (method === 'DELETE') return route.fulfill({ status: 204 });
    const body = request.postData() ? (request.postDataJSON() as Record<string, unknown>) : {};
    return json(route, method === 'POST' ? 201 : 200, { id: 'rec_test', revision: 'r2', ...body });
  });
  return handle;
}
