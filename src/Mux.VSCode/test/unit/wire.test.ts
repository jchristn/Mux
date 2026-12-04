import assert from 'node:assert/strict';
import { test } from 'node:test';
import { ApiClient } from '../../src/api/ApiClient';
import { planRecordWrites, recordChanged } from '../../src/api/recordSync';
import { pascalize, wholePage } from '../../src/api/wire';

test('pascalize converts camelCase replies but keeps map values as sent', () => {
    const out = pascalize({ items: [{ id: 'p1', colors: { surfaceAlt: '#111111' } }], totalCount: 1, pageNumber: 1 }) as Record<string, unknown>;
    assert.equal(out.Count, 1, 'a page also carries Count');
    const item = (out.Items as Array<Record<string, unknown>>)[0];
    assert.equal(item.Id, 'p1');
    assert.deepEqual(item.Colors, { surfaceAlt: '#111111' });
});

test('pascalize adds Error to an error reply', () => {
    const out = pascalize({ code: 'NotFound', message: 'No such thing.' }) as Record<string, unknown>;
    assert.equal(out.Error, 'NotFound');
    assert.equal(out.Message, 'No such thing.');
});

test('wholePage asks for the largest page unless a size is chosen', () => {
    assert.equal(wholePage('/v3.0/api/prompts'), '/v3.0/api/prompts?pageSize=1000');
    assert.equal(wholePage('/v3.0/api/usage/events?range=day'), '/v3.0/api/usage/events?range=day&pageSize=1000');
    assert.equal(wholePage('/v3.0/api/usage/events?pageSize=50'), '/v3.0/api/usage/events?pageSize=50');
});

test('recordChanged treats a blank secret as unchanged', () => {
    assert.equal(recordChanged({ Id: 'a', Name: 'x', ApiKeySet: true }, { Id: 'a', Name: 'x', ApiKey: '' }), false);
    assert.equal(recordChanged({ Id: 'a', Name: 'x' }, { Name: 'y' }), true);
});

test('planRecordWrites creates, replaces, duplicates, and deletes only what changed', () => {
    const current = [{ Id: 'a', Name: 'alpha', V: 1 }, { Id: 'b', Name: 'beta', V: 1 }, { Id: 'c', Name: 'gamma', V: 1 }];
    const items = [
        { Id: 'a', Name: 'alpha', V: 1 },
        { Id: 'b', Name: 'beta', V: 2 },
        { Id: 'b', Name: 'beta copy', V: 2 },
        { Name: 'delta', V: 1 },
    ];
    const writes = planRecordWrites(current, items, true);
    assert.deepEqual(writes.map((w) => [w.kind, w.id ?? null]), [['replace', 'b'], ['duplicate', 'b'], ['create', null], ['delete', 'c']]);
    assert.deepEqual(planRecordWrites(current, items, false).map((w) => w.kind), ['replace', 'duplicate', 'create']);
});

test('planRecordWrites matches a record without an id by name', () => {
    const writes = planRecordWrites([{ Id: 'a', Name: 'alpha', V: 1 }], [{ Name: 'alpha', V: 2 }], true);
    assert.deepEqual(writes.map((w) => [w.kind, w.id]), [['replace', 'a']]);
});

test('putMcpServers writes one record at a time and deletes the server left out', async () => {
    const calls: string[] = [];
    globalThis.fetch = (async (input: unknown, init?: { method?: string; body?: string }) => {
        const method = init?.method ?? 'GET';
        const url = String(input).replace('http://127.0.0.1:8710', '');
        calls.push(`${method} ${url}`);
        if (method === 'GET') {
            return new Response(JSON.stringify({ items: [{ id: 'mcp_1', name: 'web', command: 'a' }, { id: 'mcp_2', name: 'old', command: 'b' }], pageNumber: 1, pageSize: 1000, totalCount: 2, totalPages: 1 }), { status: 200 });
        }
        return new Response('{}', { status: method === 'POST' ? 201 : 200 });
    }) as typeof fetch;

    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    await client.putMcpServers([{ Id: 'mcp_1', Name: 'web', Command: 'changed' }, { Name: 'new', Command: 'c' }]);
    assert.deepEqual(calls, [
        'GET /v3.0/api/mcp-servers?pageSize=1000',
        'PUT /v3.0/api/mcp-servers/mcp_1',
        'POST /v3.0/api/mcp-servers',
        'DELETE /v3.0/api/mcp-servers/mcp_2',
    ]);
});

test('approve posts the decision to the run approval route', async () => {
    let captured = '';
    let body = '';
    globalThis.fetch = (async (input: unknown, init?: { body?: string }) => {
        captured = String(input);
        body = init?.body ?? '';
        return new Response('{"accepted":true}', { status: 200 });
    }) as typeof fetch;
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: null });
    await client.approve('run 1', 'tc_9', 'always');
    assert.equal(captured, 'http://127.0.0.1:8710/v3.0/api/runs/run%201/approvals/tc_9');
    assert.deepEqual(JSON.parse(body), { decision: 'always' });
});
