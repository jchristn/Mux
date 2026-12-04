import assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';
import * as vm from 'node:vm';
import * as ts from 'typescript';
import { test } from 'node:test';
import type { AskUserEvent } from '@mux/sdk/rest';
import { AskUserPickItem, AskUserUi, promptAskUser } from '../../src/chat/askUser';

const root = path.join(__dirname, '..', '..', '..');
const strings = { yes: 'Ja', no: 'Nein', other: 'Andere...', otherPrompt: 'Antwort eingeben' };

function question(extra: Partial<AskUserEvent> = {}): AskUserEvent {
    return {
        eventType: 'ask_user', runId: 'run_1', sessionId: 'ses_1', questionId: 'q_1', question: 'Which database?',
        options: [{ label: 'Postgres', description: 'relational' }, { label: 'Redis' }], multiSelect: false, allowOther: true, allowSkip: true, timeoutSeconds: 900,
        ...extra,
    };
}

/** A fake UI that records what it was shown and picks entries by wire value (or `other`), or closes. */
function ui(choose: string[] | undefined, typed?: string): AskUserUi & { shown: AskUserPickItem[]; many: boolean | undefined; asked: boolean } {
    const fake = {
        shown: [] as AskUserPickItem[], many: undefined as boolean | undefined, asked: false,
        pick: async (items: AskUserPickItem[], options: { canPickMany: boolean }) => {
            fake.shown = items;
            fake.many = options.canPickMany;
            return choose === undefined ? undefined : items.filter((i) => (i.other ? choose.includes('other') : choose.includes(i.value)));
        },
        input: async () => { fake.asked = true; return typed; },
    };
    return fake;
}

test('ask_user single choice shows labels with descriptions and an Other entry, and sends the label', async () => {
    const fake = ui(['Postgres']);
    assert.deepEqual(await promptAskUser(question(), fake, strings), { answers: ['Postgres'] });
    assert.equal(fake.many, false);
    assert.deepEqual(fake.shown.map((i) => [i.label, i.description]), [['Postgres', 'relational'], ['Redis', undefined], ['Andere...', undefined]]);
});

test('ask_user multi-select sends every chosen label', async () => {
    const fake = ui(['Postgres', 'Redis']);
    assert.deepEqual(await promptAskUser(question({ multiSelect: true }), fake, strings), { answers: ['Postgres', 'Redis'] });
    assert.equal(fake.many, true);
});

test('ask_user Other asks for free text and sends it; a closed text box dismisses', async () => {
    const typed = ui(['other'], '  SQLite  ');
    assert.deepEqual(await promptAskUser(question(), typed, strings), { answers: [], other: 'SQLite' });
    assert.equal(typed.asked, true);
    assert.deepEqual(await promptAskUser(question(), ui(['other'], undefined), strings), { skip: true });
    assert.deepEqual(await promptAskUser(question({ multiSelect: true }), ui(['Redis', 'other'], 'Valkey'), strings), { answers: ['Redis'], other: 'Valkey' });
    const noOther = ui(['Redis']);
    await promptAskUser(question({ allowOther: false }), noOther, strings);
    assert.equal(noOther.shown.some((i) => i.other), false);
});

test('ask_user confirm shows localized yes and no and sends the wire labels Yes and No', async () => {
    const yes = ui(['Yes']);
    assert.deepEqual(await promptAskUser(question({ kind: 'confirm', options: [], question: 'Ship it?' }), yes, strings), { answers: ['Yes'] });
    assert.deepEqual(yes.shown.map((i) => [i.label, i.value]), [['Ja', 'Yes'], ['Nein', 'No']]);
    assert.equal(yes.many, false);
    assert.deepEqual(await promptAskUser(question({ kind: 'confirm', options: [] }), ui(['No']), strings), { answers: ['No'] });
});

test('ask_user closing the pick dismisses the question', async () => {
    assert.deepEqual(await promptAskUser(question(), ui(undefined), strings), { skip: true });
    assert.deepEqual(await promptAskUser(question({ kind: 'confirm' }), ui(undefined), strings), { skip: true });
    assert.deepEqual(await promptAskUser(question({ multiSelect: true }), ui([]), strings), { skip: true });
});

test('every ask_user string has a translation in every runtime l10n bundle', () => {
    const source = fs.readFileSync(path.join(root, 'src', 'chat', 'askUserUi.ts'), 'utf8');
    const keys = [...new Set([...source.matchAll(/l10n\.t\(\s*'((?:[^'\\]|\\.)*)'/g)].map((m: RegExpMatchArray) => m[1]))];
    assert.equal(keys.length, 6);
    for (const file of fs.readdirSync(path.join(root, 'l10n'))) {
        const bundle = JSON.parse(fs.readFileSync(path.join(root, 'l10n', file), 'utf8'));
        assert.deepEqual(keys.filter((k) => typeof bundle[k] !== 'string' || bundle[k].length === 0), [], file);
    }
});

/** Loads an extension source file in a sandbox: `vscode` is the mock, the chat modules are the real ones. */
function load(relative: string, vscode: object, stubs: Record<string, object>): any {
    const file = path.join(root, 'src', relative);
    const compiled = ts.transpileModule(fs.readFileSync(file, 'utf8'), { compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 } }).outputText;
    const sandbox = {
        exports: {}, console, AbortController, setTimeout,
        require: (name: string) => {
            if (name === 'vscode') return vscode;
            if (name in stubs) return stubs[name];
            if (name.startsWith('./')) return load(path.join(path.dirname(relative), name + '.ts'), vscode, stubs);
            if (name.startsWith('@mux/')) return require(name);
            return {};
        },
    };
    vm.runInNewContext(compiled, sandbox);
    return sandbox.exports;
}

test('a run that asks a question is answered from the extension', async () => {
    const picks: Array<{ title: string; labels: string[] }> = [];
    const vscode = {
        commands: { executeCommand: async () => {} },
        CancellationTokenSource: class { token = {}; },
        l10n: { t: (text: string) => text },
        window: {
            showQuickPick: async (items: AskUserPickItem[], options: { title: string }) => {
                picks.push({ title: options.title, labels: items.map((i) => i.label) });
                return items.find((i) => i.value === 'Yes');
            },
        },
    };
    const stubs = {
        '../config/settings': { readSettings: () => ({ contextSources: [], largeFileMode: 'inherit' }) },
        '../context/providers': { collectContext: async () => ({ items: [], unavailable: [] }), workspaceRootPath: () => '/work' },
        '../context/composePrompt': { composePrompt: (text: string) => ({ prompt: text, truncated: [] }) },
        '../util/logger': { log: () => {}, logError: (message: string, error: unknown) => { throw new Error(message + String(error)); } },
    };
    const { ChatViewProvider } = load('chat/ChatViewProvider.ts', vscode, stubs);

    let answered!: (body: unknown) => void;
    const answer = new Promise<unknown>((resolve) => { answered = resolve; });
    let request: any;
    const client = {
        streamChat: async function* (body: unknown) {
            request = body;
            yield { eventType: 'run_accepted', runId: 'run_9', sessionId: 'ses_9' };
            yield { eventType: 'ask_user', runId: 'run_9', sessionId: 'ses_9', questionId: 'q_9', question: 'Delete the branch?', kind: 'confirm', options: [{ label: 'Yes' }, { label: 'No' }], multiSelect: false, allowOther: true };
            await answer;
            yield { eventType: 'turn_completed', role: 'assistant', id: 'ses_9', content: 'Deleted.' };
        },
        mux: { answerQuestion: async (event: unknown, body: unknown) => { answered({ event, body }); return { accepted: true }; } },
    };
    const events: any[] = [];
    const provider = new ChatViewProvider({}, { getClient: async () => client });
    provider.view = { webview: { postMessage: (event: any) => events.push(event) } };
    provider.resolveEndpoint = async () => 'local';
    provider.startSessionSync = () => {};
    await provider.onMessage({ type: 'send', text: 'clean up' });

    assert.equal(request.askUser, true, 'the extension asks the server to forward ask_user');
    assert.deepEqual(JSON.parse(JSON.stringify(picks)), [{ title: 'Delete the branch?', labels: ['Yes', 'No'] }]);
    const sent: any = await answer;
    assert.equal(sent.event.questionId, 'q_9');
    assert.deepEqual(JSON.parse(JSON.stringify(sent.body)), { answers: ['Yes'] });
    assert.equal(events.find((e) => e.type === 'done')?.content, 'Deleted.');
});
