import type { ApprovalRuleDto } from '../../api';

/** The actions a rule can take; `hard-deny` is a deny rule with `hard: true`. */
export type RuleChoice = 'allow' | 'ask' | 'deny' | 'hard-deny';

/** The longest pattern the server accepts. */
export const MAX_PATTERN = 2048;
/** The longest description the server accepts. */
export const MAX_DESCRIPTION = 500;

/** A user rule ready to send: trimmed, blank pattern and description as null, `hard` only on deny. */
export function makeRule(choice: RuleChoice, tool: string, pattern: string, description: string): ApprovalRuleDto {
  const action = choice === 'hard-deny' ? 'deny' : choice;
  return {
    tool: tool.trim() || '*',
    pattern: pattern.trim() ? pattern.trim() : null,
    action,
    hard: choice === 'hard-deny',
    description: description.trim() ? description.trim() : null,
    source: 'user',
    applied: true,
  };
}

/** The choice a rule shows in the editor. */
export function choiceOf(rule: Pick<ApprovalRuleDto, 'action' | 'hard'>): RuleChoice {
  if (rule.action === 'deny') return rule.hard ? 'hard-deny' : 'deny';
  return rule.action === 'allow' ? 'allow' : 'ask';
}

// Built from a code point so no raw control character sits in the source.
const CONTROL = new RegExp('[' + String.fromCharCode(0) + '-' + String.fromCharCode(31) + String.fromCharCode(127) + ']');

/** The problem with a draft as a message key (`approvalRules.err*`), or null when the server will accept it. */
export function validateDraft(tool: string, pattern: string, description: string): string | null {
  if (!tool.trim()) return 'approvalRules.errTool';
  if (CONTROL.test(tool) || CONTROL.test(pattern)) return 'approvalRules.errControl';
  if (pattern.length > MAX_PATTERN || tool.length > MAX_PATTERN) return 'approvalRules.errLength';
  if (pattern.trim() && pattern.split('|').every((p) => !p.trim())) return 'approvalRules.errEmpty';
  if (description.length > MAX_DESCRIPTION) return 'approvalRules.errDescription';
  return null;
}

/** A copy of `rules` with the rule at `from` moved to `to` (0-based); out-of-range positions return the list unchanged. */
export function moveRule<T>(rules: readonly T[], from: number, to: number): T[] {
  const next = [...rules];
  if (from < 0 || from >= next.length || to < 0 || to >= next.length || from === to) return next;
  const [item] = next.splice(from, 1);
  next.splice(to, 0, item);
  return next;
}

/** A copy of `rules` with `rule` replacing position `index`, or appended when `index` is null or out of range. */
export function putRule<T>(rules: readonly T[], index: number | null, rule: T): T[] {
  const next = [...rules];
  if (index === null || index < 0 || index >= next.length) next.push(rule);
  else next[index] = rule;
  return next;
}

/** A copy of `rules` without position `index`. */
export function removeRule<T>(rules: readonly T[], index: number): T[] {
  return rules.filter((_, i) => i !== index);
}

/** The rules as the PUT body sends them: the read-only fields are dropped. */
export function toWire(rules: readonly ApprovalRuleDto[]): ApprovalRuleDto[] {
  return rules.map((r) => ({ ...r, source: 'user', applied: true }));
}
