import assert from 'node:assert/strict';
import { test } from 'node:test';
import { settingsPatch } from '../../src/api/ApiClient';
import { approvalRequest, toolRow } from '../../src/chat/chatEvents';
import { composePrompt, estimateTokens } from '../../src/context/composePrompt';
import { checkContract } from '../../src/server/contract';
import { formatList, formatRelativeTime, formatTokens } from '../../src/i18n/format';
import { resolveLocale } from '../../src/i18n/locales';
import { reviewFileInvocation } from '../../src/commands/skillInvocation';
import { copyButtonHtml, escapeHtml } from '../../src/manage/formCopy';
import { formatMcpValidation } from '../../src/manage/mcpValidation';
import { groupSkillsByCategory, isValidSkillCategory, KNOWN_SKILL_CATEGORIES, normalizeSkillCategory } from '../../src/manage/skillCategories';

test('composePrompt fences context before the user message and reports truncation', () => {
    const composed = composePrompt('fix this', [{ kind: 'selection', label: 'Selection', content: 'x'.repeat(20) }], 8);
    assert.ok(composed.prompt.includes('--- Selection ---'));
    assert.ok(composed.prompt.trimEnd().endsWith('fix this'));
    assert.deepEqual(composed.truncated, ['Selection']);
    assert.ok(composed.estimatedTokens > 0);
});

test('composePrompt with no context returns just the message', () => {
    const composed = composePrompt('hello', []);
    assert.equal(composed.prompt, 'hello');
    assert.deepEqual(composed.truncated, []);
});

test('estimateTokens approximates four characters per token', () => {
    assert.equal(estimateTokens('abcdefgh'), 2);
});

test('checkContract accepts a matching major and rejects others', () => {
    assert.equal(checkContract('3').compatible, true);
    assert.equal(checkContract('3.1').compatible, true);
    assert.equal(checkContract('4').compatible, false);
    assert.equal(checkContract('1.0').compatible, false);
    assert.equal(checkContract('').compatible, false);
    assert.equal(checkContract(undefined).compatible, false);
});

test('resolveLocale matches exactly, by base language, then falls back to en', () => {
    assert.equal(resolveLocale('ar').code, 'ar');
    assert.equal(resolveLocale('pt-BR').code, 'pt');
    assert.equal(resolveLocale('xx').code, 'en');
    assert.equal(resolveLocale('').code, 'en');
    assert.equal(resolveLocale('ar').direction, 'rtl');
});

test('formatters produce locale-aware output without hand-rolled strings', () => {
    assert.equal(formatList('en', ['a', 'b', 'c']), 'a, b, and c');
    assert.ok(formatTokens('en', 1500).length > 0);
    const rel = formatRelativeTime('en', new Date(1_000_000).toISOString(), 1_000_000 + 3_600_000);
    assert.ok(/hour/.test(rel));
});

test('reviewFileInvocation builds a code-review file invocation', () => {
    assert.equal(reviewFileInvocation('src/app.ts'), '/code-review file src/app.ts');
});

test('reviewFileInvocation normalizes backslashes and quotes paths with spaces', () => {
    assert.equal(reviewFileInvocation('src\\My Folder\\app.ts'), '/code-review file "src/My Folder/app.ts"');
});

test('copyButtonHtml targets the control and escapes the label', () => {
    const html = copyButtonHtml('f_Body', 'SKILL.md <draft>');
    assert.ok(html.includes('data-copy="f_Body"'));
    assert.ok(html.includes('class="copy secondary"'));
    assert.ok(html.includes('aria-label="Copy SKILL.md &lt;draft&gt; to the clipboard"'));
    assert.ok(!html.includes('<draft>'));
});

test('escapeHtml escapes markup and quotes', () => {
    assert.equal(escapeHtml('a<b>"c"&d'), 'a&lt;b&gt;&quot;c&quot;&amp;d');
    assert.equal(escapeHtml(''), '');
});

test('formatMcpValidation shows the failure cause and every detail line', () => {
    const text = formatMcpValidation({
        name: 'docs', connected: false, method: 'http', toolCount: 0, tools: [], elapsedMs: 9,
        error: "Failed to connect to HTTP MCP server 'docs' at http://localhost:9: connection refused by localhost:9",
        details: 'Request: POST http://localhost:9/mcp\r\nHint: start the MCP server',
    });
    assert.ok(text.startsWith('MCP server "docs": Failed (http, 9 ms)'));
    assert.ok(text.includes('connection refused by localhost:9'));
    assert.ok(text.includes('\nRequest: POST http://localhost:9/mcp\n'));
    assert.ok(text.includes('\nHint: start the MCP server\n'));
    assert.ok(!text.includes('\r'));
});

test('formatMcpValidation lists the tools of a connected server', () => {
    const text = formatMcpValidation({ name: 'fs', connected: true, method: 'stdio', toolCount: 2, tools: ['fs.read', 'fs.write'], elapsedMs: 40 });
    assert.ok(text.includes('Connected (stdio, 40 ms)'));
    assert.ok(text.includes('Tools (2):\n  fs.read\n  fs.write'));
    assert.ok(!text.includes('Failed'));
});

test('groupSkillsByCategory orders canonical categories first, then others alphabetically', () => {
    const groups = groupSkillsByCategory([
        { name: 'a', category: 'zeta-team' },
        { name: 'b', category: 'review' },
        { name: 'c', category: 'git' },
        { name: 'd' },
        { name: 'e', category: 'alpha-team' },
        { name: 'f', category: 'review' },
    ]);
    assert.deepEqual(groups.map((g) => g.category), ['git', 'review', 'general', 'alpha-team', 'zeta-team']);
    assert.deepEqual(groups[1].skills.map((s) => s.name), ['b', 'f']);
    assert.deepEqual(groupSkillsByCategory([]), []);
});

test('normalizeSkillCategory and isValidSkillCategory match the server rules', () => {
    assert.equal(normalizeSkillCategory('  Code Review '), 'code-review');
    assert.equal(normalizeSkillCategory('data_science'), 'data-science');
    assert.equal(normalizeSkillCategory('a -- b'), 'a-b');
    assert.equal(normalizeSkillCategory('   '), undefined);
    assert.equal(normalizeSkillCategory(undefined), undefined);
    assert.ok(isValidSkillCategory('code-review'));
    assert.ok(!isValidSkillCategory('café'));
    assert.ok(!isValidSkillCategory('a'.repeat(41)));
    assert.equal(KNOWN_SKILL_CATEGORIES[0], 'git');
    assert.ok(KNOWN_SKILL_CATEGORIES.includes('general'));
});

test('settingsPatch sends only the changed fields, section by section', () => {
    const before = { maxConcurrency: 4, skillsEnabled: true, cloud: { serverUrl: 'https://app.usemux.ai', allowRemoteToolApproval: false }, rest: { port: 8710 } };
    const after = { maxConcurrency: 8, skillsEnabled: true, cloud: { serverUrl: 'https://app.usemux.ai', allowRemoteToolApproval: true }, rest: { port: 8710 } };
    assert.deepEqual(settingsPatch(before, after), { maxConcurrency: 8, cloud: { allowRemoteToolApproval: true } });
    assert.deepEqual(settingsPatch(before, before), {});
});

test('chat stream events map to the tool and approval rows the chat view renders', () => {
    assert.deepEqual(toolRow({ eventType: 'tool_call_proposed', toolCall: { id: 'c1', name: 'fs.read', arguments: {} } }), { id: 'c1', name: 'fs.read', status: 'running', elapsedMs: 0 });
    assert.deepEqual(
        toolRow({ eventType: 'tool_call_completed', toolCallId: 'c1', toolName: 'fs.read', elapsedMs: 12, result: { toolCallId: 'c1', success: false, content: '' } }),
        { id: 'c1', name: 'fs.read', status: 'fail', elapsedMs: 12 },
    );
    const request = approvalRequest({ eventType: 'approval_requested', runId: 'r1', sessionId: 's1', toolCallId: 'c2', toolName: 'shell', arguments: { command: 'ls' }, toolAutoApproveSeconds: 5 });
    assert.deepEqual(request, { runId: 'r1', toolCallId: 'c2', name: 'shell', arguments: '{"command":"ls"}', toolAutoApproveSeconds: 5 });
    assert.equal(approvalRequest({ eventType: 'approval_requested', arguments: 'raw' }).arguments, 'raw');
});
