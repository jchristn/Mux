import { describe, expect, it } from 'vitest';
import {
  activeAfterRemove,
  describeWhen,
  draftOf,
  formatUsd,
  isCatchAll,
  makeRule,
  putProfile,
  ruleLabel,
  validateDraft,
  validateProfileName,
} from './routingModel';

describe('routing model', () => {
  it('builds rules: trims, drops unset conditions, clamps numbers, and omits when for a catch-all', () => {
    const draft = {
      ...draftOf(null),
      endpoint: ' haiku ',
      callKind: 'compaction',
      contextAbovePercent: 250,
      spendTodayAboveUsd: -3,
      name: ' cheap ',
    };
    expect(makeRule(draft)).toEqual({
      name: 'cheap',
      endpoint: 'haiku',
      when: { callKind: 'compaction', contextAbovePercent: 100, spendTodayAboveUsd: 0 },
    });
    expect(makeRule({ ...draftOf(null), endpoint: 'sonnet' })).toEqual({ endpoint: 'sonnet' });
    expect(makeRule({ ...draftOf(null), endpoint: 'x', contextAbovePercent: 0 }).when?.contextAbovePercent).toBe(1);
  });

  it('round-trips a rule through a draft', () => {
    const rule = {
      name: 'plan',
      endpoint: 'opus',
      when: { mode: 'plan', subagent: 'explore*', callKind: 'main', contextAbovePercent: 70, spendTodayAboveUsd: 5 },
    };
    expect(makeRule(draftOf(rule))).toEqual(rule);
    expect(draftOf({ endpoint: 'x', when: { mode: 'weird' } }).mode).toBe('');
  });

  it('describes conditions and labels rules like the terminal', () => {
    expect(describeWhen({ endpoint: 'x' })).toBeNull();
    expect(describeWhen({ endpoint: 'x', when: {} })).toBeNull();
    expect(describeWhen({ endpoint: 'x', when: { mode: 'plan', spendTodayAboveUsd: 5 } })).toBe(
      'mode=plan, spendToday>$5.00',
    );
    expect(describeWhen({ endpoint: 'x', when: { contextAbovePercent: 80, subagent: 'a|b' } })).toBe(
      'subagent=a|b, context>80%',
    );
    expect(isCatchAll({ endpoint: 'x', when: { callKind: null } })).toBe(true);
    expect(ruleLabel({ endpoint: 'x' }, 1)).toBe('rule 2');
    expect(ruleLabel({ endpoint: 'x', name: ' n ' }, 0)).toBe('n');
  });

  it('formats dollars', () => {
    expect(formatUsd(1.5)).toBe('$1.50');
    expect(formatUsd(0.0042)).toBe('$0.0042');
    expect(formatUsd(0)).toBe('$0.00');
  });

  it('validates drafts and profile names', () => {
    expect(validateDraft({ ...draftOf(null), endpoint: ' ' })).toBe('routing.errEndpoint');
    expect(validateDraft({ ...draftOf(null), endpoint: 'x', subagent: ' | ' })).toBe('routing.errSubagent');
    expect(validateDraft({ ...draftOf(null), endpoint: 'x' })).toBeNull();
    const profiles = [{ name: 'Frugal', rules: [] }];
    expect(validateProfileName(' ', profiles)).toBe('routing.errProfileName');
    expect(validateProfileName('frugal', profiles)).toBe('routing.errProfileDuplicate');
    expect(validateProfileName('Frugal', profiles, 'Frugal')).toBeNull();
    expect(validateProfileName('night', profiles)).toBeNull();
  });

  it('replaces and appends profiles without mutating, and turns routing off when the active one is removed', () => {
    const list = [{ name: 'a', rules: [] }];
    expect(putProfile(list, 'a', { name: 'b', rules: [] })).toEqual([{ name: 'b', rules: [] }]);
    expect(putProfile(list, null, { name: 'c', rules: [] })).toHaveLength(2);
    expect(list).toEqual([{ name: 'a', rules: [] }]);
    expect(activeAfterRemove('A', 'a')).toBeNull();
    expect(activeAfterRemove('b', 'a')).toBe('b');
    expect(activeAfterRemove(undefined, 'a')).toBeNull();
  });
});
