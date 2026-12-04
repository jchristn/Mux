import assert from 'node:assert/strict';
import { AddressInfo } from 'node:net';
import { test } from 'node:test';
import { WebSocketServer } from 'ws';
import { ConfigChangeEvent, ConfigReloader, configChangeFromFrame, reloadsFor } from '../../src/api/configEvents';
import { MirrorClient } from '../../src/mirror/MirrorClient';

function recorder(): { calls: string[]; reloader: ConfigReloader } {
    const calls: string[] = [];
    const reloader = new ConfigReloader({
        endpointPicker: () => calls.push('endpointPicker'),
        manageTree: () => calls.push('manageTree'),
        palette: () => calls.push('palette'),
    }, 10);
    return { calls, reloader };
}

test('configChangeFromFrame parses endpoints_changed', () => {
    const e = configChangeFromFrame({ eventType: 'endpoints_changed', change: 'changed', origin: 'file', endpointIds: ['ep_a', 7, 'ep_b'] });
    assert.deepEqual(e, { kind: 'endpoints', change: 'changed', endpointIds: ['ep_a', 'ep_b'] });
});

test('configChangeFromFrame parses config_changed', () => {
    const e = configChangeFromFrame({ eventType: 'config_changed', change: 'removed', section: 'mcpServers', file: 'mcp-servers.json' });
    assert.deepEqual(e, { kind: 'config', change: 'removed', section: 'mcpServers', file: 'mcp-servers.json' });
});

test('configChangeFromFrame ignores other frames and bad input', () => {
    assert.equal(configChangeFromFrame({ eventType: 'sessions_changed', sessionId: 's' }), null);
    assert.equal(configChangeFromFrame(null), null);
    assert.equal(configChangeFromFrame('endpoints_changed'), null);
});

test('reloadsFor maps each change to the views that show it', () => {
    assert.deepEqual(reloadsFor({ kind: 'endpoints', change: 'changed', endpointIds: [] }), ['endpointPicker', 'manageTree']);
    assert.deepEqual(reloadsFor({ kind: 'endpoints', change: 'invalid', endpointIds: [] }), []);
    assert.deepEqual(reloadsFor({ kind: 'config', change: 'changed', section: 'prompts', file: 'prompts.json' }), ['manageTree']);
    assert.deepEqual(reloadsFor({ kind: 'config', change: 'changed', section: 'settings', file: 'settings.json' }), ['manageTree', 'palette']);
});

test('ConfigReloader reloads the endpoint picker and Manage tree once for a burst of endpoint changes', async () => {
    const { calls, reloader } = recorder();
    reloader.handle({ kind: 'endpoints', change: 'changed', endpointIds: ['ep_a'] });
    reloader.handle({ kind: 'endpoints', change: 'changed', endpointIds: ['ep_b'] });
    reloader.handle({ kind: 'config', change: 'changed', section: 'mcpServers', file: 'mcp-servers.json' });
    assert.deepEqual(calls, [], 'nothing reloads before the delay');
    await new Promise((resolve) => setTimeout(resolve, 50));
    assert.deepEqual(calls, ['endpointPicker', 'manageTree']);
    reloader.dispose();
});

test('ConfigReloader skips an invalid endpoints file and stops after dispose', async () => {
    const { calls, reloader } = recorder();
    reloader.handle({ kind: 'endpoints', change: 'invalid', endpointIds: [] });
    await new Promise((resolve) => setTimeout(resolve, 30));
    assert.deepEqual(calls, []);
    reloader.handle({ kind: 'config', change: 'changed', section: 'settings', file: 'settings.json' });
    reloader.dispose();
    await new Promise((resolve) => setTimeout(resolve, 30));
    assert.deepEqual(calls, [], 'a disposed reloader runs nothing');
});

test('ConfigReloader keeps going when one reload throws', () => {
    const calls: string[] = [];
    const reloader = new ConfigReloader({
        endpointPicker: () => { throw new Error('boom'); },
        manageTree: () => calls.push('manageTree'),
    }, 10_000);
    reloader.handle({ kind: 'endpoints', change: 'changed', endpointIds: ['ep_a'] });
    assert.deepEqual(reloader.flush(), ['manageTree']);
    assert.deepEqual(calls, ['manageTree']);
    reloader.dispose();
});

test('MirrorClient in all mode delivers endpoints_changed and config_changed to onConfigChanged', async () => {
    const server = new WebSocketServer({ host: '127.0.0.1', port: 0 });
    await new Promise<void>((resolve) => server.once('listening', () => resolve()));
    const port = (server.address() as AddressInfo).port;
    let authorization: string | undefined;
    server.on('connection', (socket, request) => {
        authorization = request.headers.authorization;
        socket.on('message', (data) => {
            const frame = JSON.parse(data.toString()) as { action?: string; all?: boolean };
            if (frame.action === 'subscribe' && frame.all) {
                socket.send(JSON.stringify({ eventType: 'sessions_changed', sessionId: 's1' }));
                socket.send(JSON.stringify({ eventType: 'endpoints_changed', change: 'changed', origin: 'file', endpointIds: ['ep_a'] }));
                socket.send(JSON.stringify({ eventType: 'config_changed', change: 'changed', section: 'hooks', file: 'hooks.json' }));
            }
        });
    });

    const client = new MirrorClient(`http://127.0.0.1:${port}`, 'k');
    const events: ConfigChangeEvent[] = [];
    const sessions: string[] = [];
    try {
        await new Promise<void>((resolve, reject) => {
            const timeout = setTimeout(() => reject(new Error('no configuration frames arrived')), 5000);
            client.startAll({
                onEvent: () => {},
                onError: () => {},
                onClose: () => {},
                onSessionsChanged: (id) => sessions.push(id),
                onConfigChanged: (event) => {
                    events.push(event);
                    if (events.length === 2) {
                        clearTimeout(timeout);
                        resolve();
                    }
                },
            });
        });
    } finally {
        client.stop();
        await new Promise<void>((resolve) => server.close(() => resolve()));
    }

    assert.equal(authorization, 'Bearer k');
    assert.deepEqual(sessions, ['s1'], 'sessions_changed still goes to onSessionsChanged');
    assert.deepEqual(events, [
        { kind: 'endpoints', change: 'changed', endpointIds: ['ep_a'] },
        { kind: 'config', change: 'changed', section: 'hooks', file: 'hooks.json' },
    ]);
});
