import assert from 'node:assert/strict';
import { test } from 'node:test';
import { approvalRequest, isApprovalDecision } from '../../src/chat/chatEvents';
import { actionWord, approvalRuleRows } from '../../src/manage/approvalRules';

test('approval rule rows list user rules then project rules, with skipped project allow rules marked', () => {
    const rows = approvalRuleRows({
        rules: [
            { tool: 'run_process', pattern: 'dotnet test *', action: 'allow', hard: false, description: null, source: 'user', applied: true },
            { tool: 'run_process', pattern: 'rm -rf *', action: 'deny', hard: true, description: 'never', source: 'user', applied: true },
        ],
        projectRules: [{ tool: 'run_process', pattern: 'make *', action: 'allow', hard: false, description: null, source: 'project', applied: false }],
    });
    assert.deepEqual(rows.map((r) => r.label), ['allow run_process', 'hard deny run_process', 'allow run_process']);
    assert.deepEqual(rows.map((r) => r.position), [1, 2, 1]);
    assert.equal(rows[1].description, 'never');
    assert.equal(rows[2].source, 'project');
    assert.equal(rows[2].applied, false);
    assert.deepEqual(approvalRuleRows(null), []);
    assert.equal(approvalRuleRows({ rules: [{ tool: '', pattern: null, action: 'ask', hard: false, source: 'user', applied: true }] })[0].label, 'ask *');
});

test('action words', () => {
    assert.equal(actionWord({ action: 'deny', hard: false }), 'deny');
    assert.equal(actionWord({ action: 'deny', hard: true }), 'hard deny');
    assert.equal(actionWord({ action: 'allow', hard: false }), 'allow');
    assert.equal(actionWord({ action: 'bogus', hard: false }), 'ask');
});

test('approval prompts keep the suggested pattern and webview decisions are validated', () => {
    const withPattern = approvalRequest({ eventType: 'approval_requested', runId: 'r', toolCallId: 'c', toolName: 'run_process', arguments: '{}', suggestedPattern: 'npm run *', matchedRule: '#1 ask run_process (user)' } as never);
    assert.equal(withPattern.suggestedPattern, 'npm run *');
    assert.equal(withPattern.matchedRule, '#1 ask run_process (user)');
    const without = approvalRequest({ eventType: 'approval_requested', runId: 'r', toolCallId: 'c', toolName: 'github.x', arguments: '{}', suggestedPattern: null } as never);
    assert.equal(without.suggestedPattern, undefined);
    for (const ok of ['y', 'n', 'always', 'always-tool', 'always-pattern', 'always-pattern:npm run *']) assert.equal(isApprovalDecision(ok), true, ok);
    for (const bad of ['yes', '', 'always-pattern:', 'ALWAYS', 42, null]) assert.equal(isApprovalDecision(bad), false, String(bad));
});
