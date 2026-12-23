import assert from 'node:assert/strict';
import * as fs from 'node:fs';
import { AddressInfo } from 'node:net';
import * as path from 'node:path';
import { afterEach, test } from 'node:test';
import { WebSocketServer } from 'ws';
import { ApiError } from '@mux/sdk/rest';
import { ApiClient } from '../../src/api/ApiClient';
import type { HistoryMessage, SessionRetryResult } from '../../src/api/types';
import { historyFromMessages, lastTurnStart, prepareRetry, retryFiles, retryText } from '../../src/chat/retryTurn';
import { MirrorClient } from '../../src/mirror/MirrorClient';

const root = path.join(__dirname, '..', '..', '..');
const realFetch = globalThis.fetch;
afterEach(() => {
    globalThis.fetch = realFetch;
});

const user = (content: string, extra: Partial<HistoryMessage> = {}): HistoryMessage => ({ role: 'user', content, ...extra });
const reply = (content: string): HistoryMessage => ({ role: 'assistant', content });

function result(extra: Partial<SessionRetryResult> = {}): SessionRetryResult {
    return {
        sessionId: 's1',
        prompt: 'two',
        originalPrompt: 'two',
        messagesBefore: 4,
        messagesAfter: 2,
        removedCount: 2,
        isRepository: true,
        filesRestored: true,
        filesSkipped: false,
        messages: [
            { role: 'user', content: 'one', displayOnly: false },
            { role: 'assistant', content: 'a1', displayOnly: false },
        ],
        ...extra,
    } as SessionRetryResult;
}

test('lastTurnStart finds the last typed user message and skips notices and in-turn messages', () => {
    assert.equal(lastTurnStart([user('one'), reply('a'), user('two'), reply('b')]), 2);
    assert.equal(lastTurnStart([user('one'), reply('a'), user('fix', { origin: 'verify' }), reply('b')]), 0);
    assert.equal(lastTurnStart([user('one'), user('note', { displayOnly: true })]), 0);
    assert.equal(lastTurnStart([reply('a')]), -1);
    assert.equal(lastTurnStart([]), -1);
});

test('retryText prefers edited text, then the typed text for the composed prompt, then the saved prompt', () => {
    const last = { text: 'fix it', composed: 'ctx\n\nfix it' };
    assert.equal(retryText('ctx\n\nfix it', '  better  ', last), 'better');
    assert.equal(retryText('ctx\n\nfix it', '', last), 'fix it');
    assert.equal(retryText('other', '', last), 'other');
    assert.equal(retryText('saved', '   ', undefined), 'saved');
});

test('retryFiles reports what happened to the files', () => {
    assert.equal(retryFiles({ isRepository: false, filesRestored: false, filesSkipped: false }), 'conversationOnly');
    assert.equal(retryFiles({ isRepository: true, filesRestored: true, filesSkipped: false }), 'restored');
    assert.equal(retryFiles({ isRepository: true, filesRestored: false, filesSkipped: true }), 'skipped');
    assert.equal(retryFiles({ isRepository: true, filesRestored: false, filesSkipped: false }), 'none');
});

test('historyFromMessages keeps user, assistant, and notice messages with their origin', () => {
    const kept = historyFromMessages([
        { role: 'user', content: 'one', displayOnly: false },
        { role: 'tool', content: 'x', displayOnly: false, toolCallId: 'c' },
        { role: 'user', content: 'fb', displayOnly: false, origin: 'stop_hook' },
        { role: 'system', content: 'switched', displayOnly: true },
    ] as never);
    assert.deepEqual(kept.map((m) => m.content), ['one', 'fb', 'switched']);
    assert.equal(kept[1].origin, 'stop_hook');
    assert.equal(kept[0].origin, null);
});

test('prepareRetry rewinds a saved conversation through the server', async () => {
    const calls: Array<[string, string]> = [];
    const outcome = await prepareRetry({ retrySession: async (id, prompt) => { calls.push([id, prompt]); return result(); } }, 's1', [user('one'), reply('a1'), user('two'), reply('a2')], '', { text: 'two', composed: 'two' });
    assert.deepEqual(calls, [['s1', '']]);
    assert.deepEqual(outcome?.history.map((m) => m.content), ['one', 'a1']);
    assert.equal(outcome?.text, 'two');
    assert.equal(outcome?.files, 'restored');
});

test('prepareRetry passes edited text to the server and runs it', async () => {
    let sent = '';
    const outcome = await prepareRetry({ retrySession: async (_id, prompt) => { sent = prompt; return result({ prompt: 'better', isRepository: false, filesRestored: false }); } }, 's1', [], 'better', undefined);
    assert.equal(sent, 'better');
    assert.equal(outcome?.text, 'better');
    assert.equal(outcome?.files, 'conversationOnly');
});

test('prepareRetry resolves undefined when the server has no turn to retry, and rethrows other errors', async () => {
    const none = await prepareRetry({ retrySession: async () => { throw new ApiError(409, { code: 'Conflict', message: 'This conversation has no turn to retry.' }); } }, 's1', [], '', undefined);
    assert.equal(none, undefined);
    await assert.rejects(() => prepareRetry({ retrySession: async () => { throw new ApiError(409, { code: 'Conflict', message: 'A run is in progress for this conversation.' }); } }, 's1', [], '', undefined));
    await assert.rejects(() => prepareRetry({ retrySession: async () => { throw new Error('offline'); } }, 's1', [], '', undefined));
});

test('prepareRetry rewinds an unsaved conversation locally without calling the server', async () => {
    let called = false;
    const client = { retrySession: async () => { called = true; return result(); } };
    const history = [user('one'), reply('a1'), user('ctx\n\ntwo'), reply('a2')];
    const outcome = await prepareRetry(client, '', history, '', { text: 'two', composed: 'ctx\n\ntwo' });
    assert.equal(called, false);
    assert.deepEqual(outcome?.history.map((m) => m.content), ['one', 'a1']);
    assert.equal(outcome?.text, 'two', 'the typed text reruns so context is attached once');
    assert.equal(history.length, 4, 'the panel history is not modified');
    assert.equal(await prepareRetry(client, '', [reply('a')], '', undefined), undefined);
});

test('ApiClient.retrySession posts to the retry route with the prompt and restoreFiles', async () => {
    let url = '';
    let body = '';
    globalThis.fetch = (async (input: unknown, init?: { method?: string; body?: string }) => {
        url = String(input);
        body = String(init?.body ?? '');
        return new Response(JSON.stringify(result()), { status: 200, headers: { 'Content-Type': 'application/json' } });
    }) as typeof fetch;
    const client = new ApiClient({ baseUrl: 'http://127.0.0.1:8710', apiKey: 'k' });
    const answer = await client.retrySession('ses 1', '  ');
    assert.equal(url, 'http://127.0.0.1:8710/v3.0/api/sessions/ses%201/retry');
    assert.deepEqual(JSON.parse(body), { prompt: null, restoreFiles: true });
    assert.equal(answer.removedCount, 2);
});

test('MirrorClient delivers session_rewound to onSessionRewound', async () => {
    const server = new WebSocketServer({ host: '127.0.0.1', port: 0 });
    await new Promise<void>((resolve) => server.once('listening', () => resolve()));
    const port = (server.address() as AddressInfo).port;
    server.on('connection', (socket) => {
        socket.on('message', (data) => {
            const frame = JSON.parse(data.toString()) as { action?: string; sessionId?: string };
            if (frame.action === 'subscribe' && frame.sessionId === 's9') {
                socket.send(JSON.stringify({ eventType: 'session_rewound', sessionId: 's9', messageCount: 2, removedCount: 2, filesRestored: true }));
                socket.send(JSON.stringify({ eventType: 'transcript_changed', sessionId: 's9' }));
            }
        });
    });
    const client = new MirrorClient(`http://127.0.0.1:${port}`, 'k');
    const seen: string[] = [];
    try {
        await new Promise<void>((resolve, reject) => {
            const timeout = setTimeout(() => reject(new Error('no frames arrived')), 5000);
            client.start('s9', {
                onEvent: (e) => seen.push('event:' + e.kind),
                onError: () => {},
                onClose: () => {},
                onSessionRewound: () => seen.push('rewound'),
                onTranscriptChanged: () => {
                    seen.push('transcript');
                    clearTimeout(timeout);
                    resolve();
                },
            });
        });
    } finally {
        client.stop();
        await new Promise<void>((resolve) => server.close(() => resolve()));
    }
    assert.deepEqual(seen, ['rewound', 'transcript']);
});

test('the chat panel wires /retry, the Retry button, and session_rewound', () => {
    const provider = fs.readFileSync(path.join(root, 'src', 'chat', 'ChatViewProvider.ts'), 'utf8');
    assert.match(provider, /case '\/retry':/);
    assert.match(provider, /case 'retry':/);
    const html = fs.readFileSync(path.join(root, 'src', 'chat', 'chatHtml.ts'), 'utf8');
    assert.match(html, /"retry"\]/, 'offered in slash completion');
    assert.match(provider, /onSessionRewound/);
    assert.match(html, /'retry\.label'/);
    const webview = fs.readFileSync(path.join(root, 'dashboard', 'chat', 'main.js'), 'utf8');
    assert.match(webview, /type: 'retry'/);
    assert.match(webview, /role-user/);
});

function loadProvider(): any {
    // eslint-disable-next-line @typescript-eslint/no-require-imports
    const ts = require('typescript');
    // eslint-disable-next-line @typescript-eslint/no-require-imports
    const vm = require('node:vm');
    const vscode = { commands: { executeCommand: async () => {} }, CancellationTokenSource: class { token = {}; }, l10n: { t: (text: string, ...args: string[]) => text.replace('{0}', args[0] ?? '') } };
    const load = (relative: string): any => {
        const text = fs.readFileSync(path.join(root, 'src', relative), 'utf8');
        const compiled = ts.transpileModule(text, { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } }).outputText;
        const sandbox = { exports: {}, require: (name: string) => (name === 'vscode' ? vscode : name === './retryTurn' ? load('chat/retryTurn.ts') : name === '@mux/sdk/rest' ? { ApiError } : name === '../util/logger' ? { log: () => {}, logError: () => {} } : {}), console, AbortController, setTimeout };
        vm.runInNewContext(compiled, sandbox);
        return sandbox.exports;
    };
    return load('chat/ChatViewProvider.ts').ChatViewProvider;
}

test('the panel says there is nothing to retry for an empty conversation', async () => {
    const ChatViewProvider = loadProvider();
    const events: any[] = [];
    const provider = new ChatViewProvider({}, { getClient: async () => ({}) });
    provider.view = { webview: { postMessage: (event: any) => events.push(event) } };
    await provider.onMessage({ type: 'send', text: '/retry' });
    assert.equal(events.at(-1).type, 'notice');
    assert.equal(events.at(-1).message, 'There is no turn to retry.');
});

test('the panel refuses to retry while a turn runs', async () => {
    const ChatViewProvider = loadProvider();
    const events: any[] = [];
    const provider = new ChatViewProvider({}, { getClient: async () => ({}) });
    provider.view = { webview: { postMessage: (event: any) => events.push(event) } };
    provider.activeRun = new AbortController();
    await provider.onMessage({ type: 'retry' });
    assert.match(events.at(-1).message, /Wait for the current turn/);
});

test('the panel shows a server failure as a retry error and keeps its transcript', async () => {
    const ChatViewProvider = loadProvider();
    const events: any[] = [];
    const client = { retrySession: async () => { throw new ApiError(409, { code: 'Conflict', message: 'A run is in progress for this conversation.' }); } };
    const provider = new ChatViewProvider({}, { getClient: async () => client });
    provider.view = { webview: { postMessage: (event: any) => events.push(event) } };
    provider.sessionId = 's1';
    provider.history = [user('one'), reply('a1')];
    await provider.onMessage({ type: 'send', text: '/retry shorter' });
    assert.equal(events.at(-1).type, 'error');
    assert.match(events.at(-1).message, /^Retry failed: /);
    assert.equal(provider.history.length, 2);
});

test('the panel reloads the transcript when another surface rewinds the session', async () => {
    const ChatViewProvider = loadProvider();
    const events: any[] = [];
    const provider = new ChatViewProvider({}, { getClient: async () => ({}) });
    provider.view = { webview: { postMessage: (event: any) => events.push(event) } };
    provider.sessionId = 's1';
    provider.history = [user('one'), reply('a1'), user('two'), reply('a2')];
    provider.lastTurn = { text: 'two', composed: 'two' };
    provider.client = { getSessionDetail: async () => ({ id: 's1', title: 'T', messages: [{ role: 'user', content: 'one', displayOnly: false }, { role: 'assistant', content: 'a1', displayOnly: false }] }) };
    await provider.reloadSessionSilent('s1', true);
    assert.equal(provider.history.length, 2);
    assert.equal(events.at(-1).type, 'load');
});
