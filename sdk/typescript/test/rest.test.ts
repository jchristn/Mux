// Tests of the /v3.0 REST client against a recording mock fetch: URLs, authentication, bodies, errors, paging, the
// chat stream, and coverage of every operation in the generated manifest.
import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";

import { ApiError, MuxClient, MuxHttp, collectAll, queryString, type Page } from "../src/rest/index.ts";

interface Recorded {
  url: string;
  method: string;
  headers: Record<string, string>;
  body: string | undefined;
  credentials: string | undefined;
}

type Responder = (req: Recorded) => Response | Promise<Response>;

function mockFetch(responder: Responder = () => json(200, {})): { fetch: (url: string, init: RequestInit) => Promise<Response>; calls: Recorded[] } {
  const calls: Recorded[] = [];
  const fetch = async (url: string, init: RequestInit): Promise<Response> => {
    const req: Recorded = {
      url,
      method: init.method ?? "GET",
      headers: { ...(init.headers as Record<string, string>) },
      body: init.body as string | undefined,
      credentials: init.credentials,
    };
    calls.push(req);
    return await responder(req);
  };
  return { fetch, calls };
}

function json(status: number, body: unknown, headers: Record<string, string> = {}): Response {
  return new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json", ...headers } });
}

const manifest = JSON.parse(readFileSync(fileURLToPath(new URL("../src/rest/generated/operations.json", import.meta.url)), "utf8")) as Array<{
  operationId: string;
  method: string;
  path: string;
  group: string;
  hasBody: boolean;
  hasQuery: boolean;
}>;

test("defaults to 127.0.0.1:8710 and sends the key as a bearer header", async () => {
  const { fetch, calls } = mockFetch(() => json(200, { status: "ok" }));
  const client = new MuxClient({ apiKey: "mux_k", fetch });
  await client.health.getHealth();
  assert.equal(calls[0].url, "http://127.0.0.1:8710/v3.0/api/health");
  assert.equal(calls[0].method, "GET");
  assert.equal(calls[0].headers["Authorization"], "Bearer mux_k");
  assert.equal(calls[0].headers["Accept"], "application/json");
});

test("keeps a relay path prefix, resolves key and header providers, and passes credentials", async () => {
  const { fetch, calls } = mockFetch(() => json(200, {}));
  let n = 0;
  const client = new MuxClient({
    baseUrl: "https://cloud.example/relay/m/mch_1/",
    apiKey: async () => "key" + ++n,
    headers: () => ({ "X-Relay": "r" }),
    credentials: "include",
    fetch,
  });
  await client.sessions.getSession("ses 1/x");
  await client.sessions.getSession("ses_2");
  assert.equal(calls[0].url, "https://cloud.example/relay/m/mch_1/v3.0/api/sessions/ses%201%2Fx");
  assert.equal(calls[0].headers["Authorization"], "Bearer key1");
  assert.equal(calls[1].headers["Authorization"], "Bearer key2");
  assert.equal(calls[0].headers["X-Relay"], "r");
  assert.equal(calls[0].credentials, "include");
});

test("builds query strings: skips empty values, ISO dates, repeated arrays", () => {
  assert.equal(queryString({ a: 1, b: undefined, c: null, d: "", e: true }), "?a=1&e=true");
  assert.equal(queryString({ fromUtc: new Date(Date.UTC(2026, 11, 3, 1, 2, 3)) }), "?fromUtc=2026-12-03T01%3A02%3A03.000Z");
  assert.equal(queryString({ tag: ["a:b", "c:d"] }), "?tag=a%3Ab&tag=c%3Ad");
  assert.equal(queryString(undefined), "");
});

test("sends JSON bodies and typed list queries", async () => {
  const { fetch, calls } = mockFetch((req) => json(req.method === "POST" ? 201 : 200, { id: "ses_1", items: [], pageNumber: 2, pageSize: 10, totalCount: 0, totalPages: 0 }));
  const client = new MuxClient({ apiKey: "k", fetch });
  const created = await client.sessions.createSession({ title: "T", messages: [{ role: "user", content: "hi" }] });
  assert.equal(created.id, "ses_1");
  assert.equal(calls[0].method, "POST");
  assert.equal(calls[0].headers["Content-Type"], "application/json");
  assert.deepEqual(JSON.parse(calls[0].body ?? ""), { title: "T", messages: [{ role: "user", content: "hi" }] });
  const page = await client.sessions.listSessions({ pageNumber: 2, pageSize: 10, sortBy: "updatedUtc", sortDir: "desc", label: "wip" });
  assert.equal(page.pageNumber, 2);
  assert.equal(calls[1].url, "http://127.0.0.1:8710/v3.0/api/sessions?pageNumber=2&pageSize=10&sortBy=updatedUtc&sortDir=desc&label=wip");
  await client.settings.patchSettings({ maxTokens: 2048 });
  assert.equal(calls[2].method, "PATCH");
  assert.equal(calls[2].url, "http://127.0.0.1:8710/v3.0/api/settings");
});

test("reads and replaces approval rules", async () => {
  const body = { rules: [{ tool: "run_process", pattern: "dotnet test *", action: "allow", hard: false, description: null, source: "user", applied: true }], projectRules: [], projectRoot: "", projectFile: "", projectTrusted: false, warnings: [] };
  const { fetch, calls } = mockFetch(() => json(200, body));
  const client = new MuxClient({ apiKey: "k", fetch });
  const read = await client.settings.getApprovalRules({ workingDirectory: "/src/app" });
  assert.equal(read.rules[0].pattern, "dotnet test *");
  assert.equal(calls[0].method, "GET");
  assert.equal(calls[0].url, "http://127.0.0.1:8710/v3.0/api/settings/approval-rules?workingDirectory=%2Fsrc%2Fapp");
  await client.settings.putApprovalRules({ rules: [{ tool: "run_process", pattern: "git push*", action: "deny" }] });
  assert.equal(calls[1].method, "PUT");
  assert.equal(calls[1].url, "http://127.0.0.1:8710/v3.0/api/settings/approval-rules");
  assert.deepEqual(JSON.parse(calls[1].body ?? ""), { rules: [{ tool: "run_process", pattern: "git push*", action: "deny" }] });
});

test("reads text exports with the file's Accept header and 204s as void", async () => {
  const { fetch, calls } = mockFetch((req) => (req.method === "DELETE" ? new Response(null, { status: 204 }) : new Response("# Title\n", { status: 200, headers: { "Content-Type": "text/markdown" } })));
  const client = new MuxClient({ apiKey: "k", fetch });
  const text = await client.sessions.exportSession("ses_1", { format: "md" });
  assert.equal(text, "# Title\n");
  assert.equal(calls[0].headers["Accept"], "text/markdown, text/html");
  assert.equal(calls[0].url, "http://127.0.0.1:8710/v3.0/api/sessions/ses_1/export?format=md");
  assert.equal(await client.audit.deleteAuditRecord("aud_1"), undefined);
});

test("turns an ErrorResponse into ApiError with code, requestId, and field errors", async () => {
  const { fetch } = mockFetch(() =>
    json(400, { code: "ValidationFailed", message: "Invalid.", requestId: "req_1", errors: [{ field: "messages", code: "Required", message: "messages is required." }], detailCode: "X" }),
  );
  const client = new MuxClient({ apiKey: "k", fetch });
  await assert.rejects(client.sessions.createSession({}), (err: unknown) => {
    assert.ok(err instanceof ApiError);
    assert.equal(err.status, 400);
    assert.equal(err.code, "ValidationFailed");
    assert.equal(err.requestId, "req_1");
    assert.equal(err.errors[0].field, "messages");
    assert.equal(err.detailCode, "X");
    assert.equal(err.message, "Invalid.");
    return true;
  });
});

test("an error without a JSON body takes its code from the status and the X-Request-Id header", async () => {
  const { fetch } = mockFetch(() => new Response("gateway down", { status: 502, headers: { "X-Request-Id": "req_h" } }));
  const err = await new MuxClient({ fetch }).health.getHealth().catch((e: unknown) => e);
  assert.ok(err instanceof ApiError);
  assert.equal(err.code, "InternalError");
  assert.equal(err.requestId, "req_h");
  const notFound = new ApiError(404, undefined);
  assert.equal(notFound.code, "NotFound");
  assert.ok(notFound.isNotFound);
});

test("a transport failure is ApiError status 0 NetworkError; an abort propagates unchanged", async () => {
  const failing = new MuxClient({ fetch: async () => { throw new TypeError("fetch failed"); } });
  const err = await failing.health.getHealth().catch((e: unknown) => e);
  assert.ok(err instanceof ApiError);
  assert.equal(err.status, 0);
  assert.equal(err.code, "NetworkError");
  const aborting = new MuxClient({ fetch: async () => { throw new DOMException("aborted", "AbortError"); } });
  const abort = await aborting.health.getHealth().catch((e: unknown) => e);
  assert.equal((abort as Error).name, "AbortError");
});

test("collectAll walks every page", async () => {
  const pages: Record<number, Page<number>> = {
    1: { items: [1, 2], pageNumber: 1, pageSize: 2, totalCount: 5, totalPages: 3 },
    2: { items: [3, 4], pageNumber: 2, pageSize: 2, totalCount: 5, totalPages: 3 },
    3: { items: [5], pageNumber: 3, pageSize: 2, totalCount: 5, totalPages: 3 },
  };
  const { fetch, calls } = mockFetch((req) => json(200, pages[Number(new URL(req.url).searchParams.get("pageNumber"))]));
  const http = new MuxHttp({ fetch });
  const all = await collectAll((pageNumber) => http.request<Page<number>>({ method: "GET", path: "/v3.0/api/x", query: { pageNumber, pageSize: 2 } }));
  assert.deepEqual(all, [1, 2, 3, 4, 5]);
  assert.equal(calls.length, 3);
});

test("every operation in the generated manifest is a client method that calls its method and path", async () => {
  const { fetch, calls } = mockFetch((req) => (req.method === "DELETE" ? new Response(null, { status: 204 }) : json(200, {})));
  const client = new MuxClient({ apiKey: "k", fetch }) as unknown as Record<string, Record<string, (...args: unknown[]) => unknown>>;
  let covered = 0;
  for (const op of manifest) {
    if (op.group === "client") continue;
    const group = client[op.group];
    assert.ok(group, "group " + op.group);
    const fn = group[op.operationId];
    assert.equal(typeof fn, "function", op.operationId);
    const pathParams = [...op.path.matchAll(/\{([^}]+)\}/g)].map((m, i) => "p" + i);
    const args: unknown[] = [...pathParams];
    if (op.hasBody) args.push({});
    if (op.hasQuery) args.push({});
    await (fn.apply(group, args) as Promise<unknown>);
    const last = calls[calls.length - 1];
    let i = 0;
    const expected = "http://127.0.0.1:8710" + op.path.replace(/\{[^}]+\}/g, () => "p" + i++);
    assert.equal(last.method, op.method, op.operationId);
    assert.equal(last.url, expected, op.operationId);
    covered++;
  }
  assert.ok(covered >= 150, "covered " + covered + " operations");
  assert.ok(manifest.some((op) => op.operationId === "chatStream" && op.group === "client"), "chatStream is hand-written");
});

test("sendUnchecked returns a non-2xx answer unread and sends bodyText as given", async () => {
  const { fetch, calls } = mockFetch(() => json(404, { code: "NotFound", message: "No such thing." }));
  const http = new MuxHttp({ apiKey: "k", fetch });
  const response = await http.sendUnchecked({ method: "POST", path: "/v3.0/api/x", bodyText: '{ "a": 1 }' }, { headers: { "X-Extra": "1" } });
  assert.equal(response.status, 404);
  assert.deepEqual(await response.json(), { code: "NotFound", message: "No such thing." });
  assert.equal(calls[0].body, '{ "a": 1 }');
  assert.equal(calls[0].headers["Content-Type"], "application/json");
  assert.equal(calls[0].headers["Authorization"], "Bearer k");
  assert.equal(calls[0].headers["X-Extra"], "1");
  await assert.rejects(http.send({ method: "GET", path: "/v3.0/api/x" }), (err: unknown) => err instanceof ApiError && err.code === "NotFound");
});

test("a 429 takes retryAfterSeconds from the Retry-After header when the body has none", async () => {
  const { fetch } = mockFetch(() => json(429, { code: "TooManyAttempts", message: "Slow down." }, { "Retry-After": "7" }));
  const err = await new MuxClient({ fetch }).health.getHealth().catch((e: unknown) => e);
  assert.ok(err instanceof ApiError);
  assert.equal(err.retryAfterSeconds, 7);
  assert.equal(err.code, "TooManyAttempts");
});

test("openApiDocument reads /openapi.json and socketUrl asks for a ticket", async () => {
  const { fetch, calls } = mockFetch((req) => (req.url.endsWith("/ws-tickets") ? json(200, { ticket: "t k" }) : json(200, { openapi: "3.1.0" })));
  const client = new MuxClient({ baseUrl: "https://relay.example/m/mch_1/", fetch });
  assert.deepEqual(await client.openApiDocument(), { openapi: "3.1.0" });
  assert.equal(calls[0].url, "https://relay.example/m/mch_1/openapi.json");
  assert.equal(await client.socketUrl(), "wss://relay.example/m/mch_1/v3.0/ws?ticket=t%20k");
  assert.equal(calls[1].method, "POST");
  assert.equal(calls[1].url, "https://relay.example/m/mch_1/v3.0/api/ws-tickets");
});

test("pricing source: read, choose, refresh, and list providers", async () => {
  const status = { source: "weathertop", displayName: "Weathertop", known: true, remote: true, stale: false, providerModelCount: 190 };
  const { fetch, calls } = mockFetch((req) => {
    if (req.url.endsWith("/pricing/refresh")) return json(200, { source: "weathertop", success: false, skipped: false, errorCode: "network", modelCount: 0 });
    if (req.url.includes("/pricing/providers")) return json(200, { items: [{ name: "file", active: false }, { name: "weathertop", active: true }], pageNumber: 1, pageSize: 25, totalCount: 2, totalPages: 1 });
    return json(200, status);
  });
  const client = new MuxClient({ apiKey: "k", fetch });
  const read = await client.usage.getPricingSource();
  assert.equal(read.source, "weathertop");
  assert.equal(calls[0].url, "http://127.0.0.1:8710/v3.0/api/pricing/source");
  await client.usage.setPricingSource({ source: "weathertop", refresh: false });
  assert.equal(calls[1].method, "PUT");
  assert.deepEqual(JSON.parse(calls[1].body ?? ""), { source: "weathertop", refresh: false });
  const refreshed = await client.usage.refreshPricing();
  assert.equal(calls[2].method, "POST");
  assert.equal(refreshed.success, false);
  assert.equal(refreshed.errorCode, "network");
  const providers = await client.usage.listPricingProviders({ sortBy: "name" });
  assert.equal(calls[3].url, "http://127.0.0.1:8710/v3.0/api/pricing/providers?sortBy=name");
  assert.equal(providers.items.find((p) => p.active)?.name, "weathertop");
});
