import assert from 'node:assert/strict';
import { afterEach, test } from 'node:test';
import { ApiClient } from '../../src/api/ApiClient';

const realFetch = globalThis.fetch;

afterEach(() => {
    globalThis.fetch = realFetch;
});

interface CapturedCall {
    url: string;
    method: string;
    authorization: string | undefined;
}

function stubFetch(status: number): CapturedCall {
    const captured: CapturedCall = { url: '', method: '', authorization: undefined };
    globalThis.fetch = (async (input: unknown, init?: { method?: string; headers?: Record<string, string> }) => {
        captured.url = String(input);
        captured.method = init?.method ?? 'GET';
        captured.authorization = init?.headers?.Authorization;
        return new Response(status >= 400 ? '{"error":"x"}' : '', { status });
    }) as typeof fetch;
    return captured;
}

test('cancelRun posts to the run cancel route with the bearer key', async () => {
    const captured = stubFetch(200);
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710/', apiKey: 'secret' });
    await client.cancelRun('run-42');
    assert.equal(captured.url, 'http://127.0.0.1:8710/v3.0/api/runs/run-42/cancel');
    assert.equal(captured.method, 'POST');
    assert.equal(captured.authorization, 'Bearer secret');
});

test('cancelRun swallows a 404 so a redundant cancel is harmless', async () => {
    stubFetch(404);
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    await client.cancelRun('gone'); // must not throw
});

test('cancelRun rethrows a non-404 error', async () => {
    stubFetch(500);
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    await assert.rejects(() => client.cancelRun('boom'));
});

test('buildFileContext posts to the context route and returns the built block', async () => {
    let capturedUrl = '';
    let capturedMethod = '';
    let capturedBody = '';
    globalThis.fetch = (async (input: unknown, init?: { method?: string; body?: string }) => {
        capturedUrl = String(input);
        capturedMethod = init?.method ?? 'GET';
        capturedBody = init?.body ?? '';
        return new Response(JSON.stringify({ text: 'Structural map (3 entries): …', mode: 'map', inlined: false, outlineEntryCount: 3, fromCache: false }), { status: 200 });
    }) as typeof fetch;

    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: 'secret' });
    const result = await client.buildFileContext({ path: 'src/big.cs', content: 'x'.repeat(100), mode: 'summarize', endpointName: 'claude' });

    assert.equal(capturedUrl, 'http://127.0.0.1:8710/v3.0/api/context/file');
    assert.equal(capturedMethod, 'POST');
    assert.equal(result.mode, 'map');
    assert.equal(result.outlineEntryCount, 3);
    assert.ok(capturedBody.includes('src/big.cs'), 'the request carries the file path');
    assert.ok(capturedBody.includes('summarize'), 'the request carries the mode');
    assert.ok(capturedBody.includes('claude'), 'the request carries the selected endpoint');
});

test('expandSkill posts the slash text and working directory and returns the expansion', async () => {
    let capturedUrl = '';
    let capturedMethod = '';
    let capturedBody = '';
    globalThis.fetch = (async (input: unknown, init?: { method?: string; body?: string }) => {
        capturedUrl = String(input);
        capturedMethod = init?.method ?? 'GET';
        capturedBody = init?.body ?? '';
        return new Response(JSON.stringify({ matched: true, skill: 'code-review', arguments: 'file src/a.ts', prompt: 'Run the "code-review" skill...', isPlaybook: false }), { status: 200 });
    }) as typeof fetch;

    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: 'secret' });
    const result = await client.expandSkill('/code-review file src/a.ts', '/work/repo');
    assert.equal(capturedUrl, 'http://127.0.0.1:8710/v3.0/api/skills/expand');
    assert.equal(capturedMethod, 'POST');
    assert.deepEqual(JSON.parse(capturedBody), { input: '/code-review file src/a.ts', workingDirectory: '/work/repo' });
    assert.equal(result.matched, true);
    assert.equal(result.skill, 'code-review');
});

test('expandSkill sends a null working directory when none is given and reports no match', async () => {
    let capturedBody = '';
    globalThis.fetch = (async (_input: unknown, init?: { body?: string }) => {
        capturedBody = init?.body ?? '';
        return new Response(JSON.stringify({ matched: false, skill: '', arguments: '', prompt: '', isPlaybook: false }), { status: 200 });
    }) as typeof fetch;

    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    const result = await client.expandSkill('/no-such-skill');
    assert.equal(JSON.parse(capturedBody).workingDirectory, null);
    assert.equal(result.matched, false);
});

test('completeFiles sends the prefix, working directory, and max as a query and returns the paths', async () => {
    let capturedUrl = '';
    let capturedMethod = '';
    globalThis.fetch = (async (input: unknown, init?: { method?: string }) => {
        capturedUrl = String(input);
        capturedMethod = init?.method ?? 'GET';
        return new Response(JSON.stringify({ workingDirectory: '/work/repo', prefix: 'app', paths: ['src/app.ts', 'My Docs/'], mentions: ['@src/app.ts', '@"My Docs/"'] }), { status: 200 });
    }) as typeof fetch;

    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    const result = await client.completeFiles('app', '/work/repo', 5);
    const url = new URL(capturedUrl);
    assert.equal(url.pathname, '/v3.0/api/files/complete');
    assert.equal(url.searchParams.get('prefix'), 'app');
    assert.equal(url.searchParams.get('workingDirectory'), '/work/repo');
    assert.equal(url.searchParams.get('max'), '5');
    assert.equal(capturedMethod, 'GET');
    assert.deepEqual(result.paths, ['src/app.ts', 'My Docs/']);
    assert.equal(result.mentions[1], '@"My Docs/"');
});

test('completeFiles omits optional parameters and rejects a server error', async () => {
    let capturedUrl = '';
    globalThis.fetch = (async (input: unknown) => {
        capturedUrl = String(input);
        return new Response('{"error":"BadRequest"}', { status: 400 });
    }) as typeof fetch;

    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    await assert.rejects(() => client.completeFiles(''));
    const url = new URL(capturedUrl);
    assert.equal(url.searchParams.has('prefix'), false, 'an empty prefix is left out (the server treats both the same)');
    assert.equal(url.searchParams.has('workingDirectory'), false);
    assert.equal(url.searchParams.has('max'), false);
});

test('expandSkill rejects when the server fails', async () => {
    globalThis.fetch = (async () => new Response('{"error":"BadRequest"}', { status: 400 })) as typeof fetch;
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    await assert.rejects(() => client.expandSkill(''));
});

test('validateMcpServer posts to the saved server route and returns the failure details', async () => {
    let capturedUrl = '';
    let capturedMethod = '';
    let capturedBody = '';
    globalThis.fetch = (async (input: unknown, init?: { method?: string; body?: string }) => {
        capturedUrl = String(input);
        capturedMethod = init?.method ?? 'GET';
        capturedBody = init?.body ?? '';
        return new Response(JSON.stringify({
            name: 'docs', connected: false, method: 'http', toolCount: 0, tools: [],
            error: "Failed to connect to HTTP MCP server 'docs' at http://127.0.0.1:9: HTTP 401 Unauthorized",
            details: 'Response: HTTP 401 Unauthorized in 3 ms\nBody: {"error":"invalid token"}', elapsedMs: 12,
        }), { status: 200 });
    }) as typeof fetch;

    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    const result = await client.validateMcpServer('docs');
    assert.equal(capturedUrl, 'http://127.0.0.1:8710/v3.0/api/mcp-servers/docs/validate');
    assert.equal(capturedMethod, 'POST');
    assert.deepEqual(JSON.parse(capturedBody), {});
    assert.equal(result.connected, false);
    assert.ok(result.error?.includes('HTTP 401'));
    assert.ok(result.details?.includes('invalid token'));
});

test('validateMcpServer returns the tools of a connected server', async () => {
    globalThis.fetch = (async () => new Response(JSON.stringify({ name: 'fs', connected: true, method: 'stdio', toolCount: 2, tools: ['fs.read', 'fs.write'], error: null, details: null, elapsedMs: 80 }), { status: 200 })) as typeof fetch;
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    const result = await client.validateMcpServer('fs');
    assert.equal(result.connected, true);
    assert.deepEqual(result.tools, ['fs.read', 'fs.write']);
});

test('validateMcpServer rejects when the server is unknown', async () => {
    globalThis.fetch = (async () => new Response('{"error":"NotFound","message":"No MCP server named \'nope\'."}', { status: 404 })) as typeof fetch;
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    await assert.rejects(() => client.validateMcpServer('nope'));
});

test('setSkillCategory puts the id and category and returns the updated skill', async () => {
    let capturedUrl = '';
    let capturedMethod = '';
    let capturedBody = '';
    globalThis.fetch = (async (input: unknown, init?: { method?: string; body?: string }) => {
        capturedUrl = String(input);
        capturedMethod = init?.method ?? 'GET';
        capturedBody = init?.body ?? '';
        return new Response(JSON.stringify({ name: 'code-review', title: 'Review', description: 'd', enabled: true, valid: true, mutating: false, commands: 5, errors: [], category: 'testing', categoryOverridden: true, fileCategory: 'review' }), { status: 200 });
    }) as typeof fetch;

    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    const updated = await client.setSkillCategory('code-review', 'testing');
    assert.equal(capturedUrl, 'http://127.0.0.1:8710/v3.0/api/skills/code-review/category');
    assert.equal(capturedMethod, 'PUT');
    assert.deepEqual(JSON.parse(capturedBody), { category: 'testing' });
    assert.equal(updated.category, 'testing');
    assert.equal(updated.categoryOverridden, true);
});

test('setSkillCategory sends null to clear the override', async () => {
    let capturedBody = '';
    globalThis.fetch = (async (_input: unknown, init?: { body?: string }) => {
        capturedBody = init?.body ?? '';
        return new Response(JSON.stringify({ name: 'x', category: 'review', categoryOverridden: false }), { status: 200 });
    }) as typeof fetch;
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    const updated = await client.setSkillCategory('x', null);
    assert.deepEqual(JSON.parse(capturedBody), { category: null });
    assert.equal(updated.categoryOverridden, false);
});

test('setSkillCategory rejects a malformed category and an unknown skill', async () => {
    globalThis.fetch = (async () => new Response('{"error":"BadRequest","message":"A category uses letters, digits, and single hyphens."}', { status: 400 })) as typeof fetch;
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    await assert.rejects(() => client.setSkillCategory('x', '!!!'));
    globalThis.fetch = (async () => new Response('{"error":"NotFound","message":"No skill named nope."}', { status: 404 })) as typeof fetch;
    await assert.rejects(() => client.setSkillCategory('nope', 'review'));
});

test('getSkillCategories reads counts and the canonical list', async () => {
    let capturedUrl = '';
    globalThis.fetch = (async (input: unknown) => {
        capturedUrl = String(input);
        return new Response(JSON.stringify({ items: [{ category: 'git', count: 0, known: true }, { category: 'review', count: 5, known: true }, { category: 'my-team', count: 1, known: false }], pageNumber: 1, pageSize: 1000, totalCount: 3, totalPages: 1 }), { status: 200 });
    }) as typeof fetch;
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    const categories = await client.getSkillCategories();
    assert.equal(capturedUrl, 'http://127.0.0.1:8710/v3.0/api/skill-categories?pageSize=1000');
    assert.equal(categories.count, 2);
    assert.equal(categories.items[1].known, false);
    assert.deepEqual(categories.known, ['git', 'review']);
});

test('createBootstrapCode posts to the bootstrap-codes route with the bearer key', async () => {
    const captured: CapturedCall = { url: '', method: '', authorization: undefined };
    globalThis.fetch = (async (input: unknown, init?: { method?: string; headers?: Record<string, string> }) => {
        captured.url = String(input);
        captured.method = init?.method ?? 'GET';
        captured.authorization = init?.headers?.Authorization;
        return new Response('{"code":"c1","expiresUtc":"2026-12-01T00:01:00Z","dashboardPath":"/dashboard#code=c1"}', { status: 201 });
    }) as typeof fetch;
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: 'secret' });
    const code = await client.createBootstrapCode();
    assert.equal(captured.url, 'http://127.0.0.1:8710/v3.0/api/bootstrap-codes');
    assert.equal(captured.method, 'POST');
    assert.equal(captured.authorization, 'Bearer secret');
    assert.equal(code.dashboardPath, '/dashboard#code=c1');
});

test('saveSession replaces by id, and creates with that id when the server does not have it', async () => {
    const calls: string[] = [];
    globalThis.fetch = (async (input: unknown, init?: { method?: string; body?: string }) => {
        const method = init?.method ?? 'GET';
        calls.push(method + ' ' + String(input) + ' ' + (init?.body ?? ''));
        if (method === 'PUT') return new Response('{"code":"NotFound","message":"No session."}', { status: 404 });
        return new Response(JSON.stringify({ id: 'ses_1', title: 't', messageCount: 1 }), { status: 201 });
    }) as typeof fetch;
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    const saved = await client.saveSession({ id: 'ses_1', title: 't', messages: [{ role: 'user', content: 'hi' }] });
    assert.equal(saved.id, 'ses_1');
    assert.equal(calls[0].startsWith('PUT http://127.0.0.1:8710/v3.0/api/sessions/ses_1 '), true);
    assert.equal(calls[1].startsWith('POST http://127.0.0.1:8710/v3.0/api/sessions '), true);
    assert.equal(JSON.parse(calls[1].slice(calls[1].indexOf('{'))).id, 'ses_1');
});

test('patchSettings sends PATCH with only the changed fields and skips an empty change', async () => {
    const calls: Array<{ method: string; url: string; body: string }> = [];
    globalThis.fetch = (async (input: unknown, init?: { method?: string; body?: string }) => {
        calls.push({ method: init?.method ?? 'GET', url: String(input), body: init?.body ?? '' });
        return new Response('{"changed":["maxConcurrency"],"restartRequired":[]}', { status: 200 });
    }) as typeof fetch;
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    const before = { maxConcurrency: 4, skillsEnabled: true } as never;
    await client.patchSettings(before, { maxConcurrency: 8, skillsEnabled: true } as never);
    await client.patchSettings(before, before);
    assert.equal(calls.length, 1);
    assert.equal(calls[0].method, 'PATCH');
    assert.equal(calls[0].url, 'http://127.0.0.1:8710/v3.0/api/settings');
    assert.deepEqual(JSON.parse(calls[0].body), { maxConcurrency: 8 });
});
