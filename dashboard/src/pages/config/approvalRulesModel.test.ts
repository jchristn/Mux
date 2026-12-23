import { describe, expect, it } from 'vitest';
import { choiceOf, makeRule, moveRule, putRule, removeRule, toWire, validateDraft } from './approvalRulesModel';

describe('approval rules model', () => {
  it('builds rules: trims, blank pattern is null, hard only for hard-deny, blank tool is *', () => {
    expect(makeRule('allow', ' run_process ', ' dotnet test * ', '')).toEqual({ tool: 'run_process', pattern: 'dotnet test *', action: 'allow', hard: false, description: null, source: 'user', applied: true });
    const hard = makeRule('hard-deny', 'run_process', 'rm -rf *', 'never');
    expect(hard.action).toBe('deny');
    expect(hard.hard).toBe(true);
    expect(makeRule('ask', '  ', '   ', ' x ').tool).toBe('*');
    expect(makeRule('ask', 'a', '   ', '').pattern).toBeNull();
  });

  it('maps rules back to choices', () => {
    expect(choiceOf({ action: 'deny', hard: true })).toBe('hard-deny');
    expect(choiceOf({ action: 'deny', hard: false })).toBe('deny');
    expect(choiceOf({ action: 'allow', hard: false })).toBe('allow');
    expect(choiceOf({ action: 'weird', hard: false })).toBe('ask');
  });

  it('validates drafts the way the server does', () => {
    expect(validateDraft('run_process', 'git *', '')).toBeNull();
    expect(validateDraft(' ', '', '')).toBe('approvalRules.errTool');
    expect(validateDraft('a', 'x' + String.fromCharCode(1), '')).toBe('approvalRules.errControl');
    expect(validateDraft('a', 'x'.repeat(2049), '')).toBe('approvalRules.errLength');
    expect(validateDraft('a', ' | ', '')).toBe('approvalRules.errEmpty');
    expect(validateDraft('a', '', 'd'.repeat(501))).toBe('approvalRules.errDescription');
  });

  it('moves, replaces, appends, and removes without mutating', () => {
    const list = ['a', 'b', 'c'];
    expect(moveRule(list, 2, 0)).toEqual(['c', 'a', 'b']);
    expect(moveRule(list, 0, 5)).toEqual(list);
    expect(putRule(list, 1, 'x')).toEqual(['a', 'x', 'c']);
    expect(putRule(list, null, 'd')).toEqual(['a', 'b', 'c', 'd']);
    expect(removeRule(list, 0)).toEqual(['b', 'c']);
    expect(list).toEqual(['a', 'b', 'c']);
  });

  it('drops read-only fields on the wire', () => {
    const wired = toWire([{ tool: 't', pattern: null, action: 'allow', hard: false, description: null, source: 'project', applied: false }]);
    expect(wired[0].source).toBe('user');
    expect(wired[0].applied).toBe(true);
  });
});
