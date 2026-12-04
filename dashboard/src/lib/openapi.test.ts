import { describe, expect, it } from 'vitest';
import { curlSnippet, flattenOpenApi, resolvePath, searchOperations } from './openapi';

const doc = {
  paths: {
    '/v3.0/api/machines/{id}': {
      get: { tags: ['Machines'], summary: 'Get machine' },
      delete: { tags: ['Machines'], summary: 'Delete machine' },
    },
    '/v3.0/api/machines': {
      get: {
        tags: ['Machines'],
        summary: 'List',
        parameters: [{ name: 'online', in: 'query', schema: { type: 'boolean' } }],
      },
    },
    '/v3.0/api/health': { get: { summary: 'Health' } },
  },
};

describe('openapi helpers', () => {
  it('flattens, adds implicit path params, and flags destructive operations', () => {
    const ops = flattenOpenApi(doc);
    expect(ops).toHaveLength(4);
    const del = ops.find((o) => o.method === 'DELETE')!;
    expect(del.destructive).toBe(true);
    expect(del.parameters[0]).toMatchObject({ name: 'id', in: 'path', required: true });
    expect(ops.find((o) => o.path === '/v3.0/api/health')!.tag).toBe('Other');
  });
  it('resolves paths and searches', () => {
    const ops = flattenOpenApi(doc);
    const get = ops.find((o) => o.key === 'GET /v3.0/api/machines')!;
    expect(resolvePath(get, { 'query:online': 'true' })).toBe('/v3.0/api/machines?online=true');
    const one = ops.find((o) => o.key === 'GET /v3.0/api/machines/{id}')!;
    expect(resolvePath(one, { 'path:id': 'mch 1' })).toBe('/v3.0/api/machines/mch%201');
    expect(searchOperations(ops, 'health')).toHaveLength(1);
  });
  it('quotes curl safely', () => {
    expect(curlSnippet({ method: 'POST', url: "http://h/x'y", headers: {}, body: '{"a":1}' })).toContain(
      "'http://h/x'\\''y'",
    );
  });
});

describe('schema-driven explorer', () => {
  const spec = {
    paths: {
      '/v3.0/api/machines': {
        get: {
          operationId: 'MachineList',
          parameters: [
            { name: 'sortBy', in: 'query', schema: { type: 'string', enum: ['online', 'name'] } },
            { name: 'fromUtc', in: 'query', schema: { type: 'string', format: 'date-time' } },
          ],
          responses: {
            '200': { content: { 'application/json': { schema: { $ref: '#/components/schemas/MachineDtoPage' } } } },
          },
        },
      },
      '/v3.0/api/auth/login': {
        post: {
          requestBody: { content: { 'application/json': { schema: { $ref: '#/components/schemas/LoginRequest' } } } },
        },
      },
    },
    components: {
      schemas: {
        LoginRequest: {
          type: 'object',
          properties: {
            email: { type: 'string' },
            password: { type: 'string' },
            client: { type: 'string', enum: ['web', 'mobile'] },
            tenantId: { type: 'string', nullable: true },
            remember: { type: 'boolean' },
          },
        },
      },
    },
  };

  it('parameters carry their allowed values and format', () => {
    const list = flattenOpenApi(spec).find((o) => o.key === 'GET /v3.0/api/machines');
    expect(list?.parameters[0]).toMatchObject({ name: 'sortBy', values: ['online', 'name'] });
    expect(list?.parameters[1].format).toBe('date-time');
    expect(list?.responseSchema).toBe('MachineDtoPage');
  });

  it('bodies start from a template built from the request schema', () => {
    const login = flattenOpenApi(spec).find((o) => o.key === 'POST /v3.0/api/auth/login');
    expect(login?.bodySchema).toBe('LoginRequest');
    expect(JSON.parse(login?.bodyExample ?? '')).toEqual({
      email: '',
      password: '',
      client: 'web',
      tenantId: null,
      remember: false,
    });
  });
});
