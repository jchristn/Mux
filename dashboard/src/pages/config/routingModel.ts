import type { RoutingCondition, RoutingProfile, RoutingRule } from '../../api';

/** The call kinds a rule can name. */
export const CALL_KINDS = ['main', 'compaction', 'summary', 'title'] as const;

/** A rule being edited: every condition as form text, `''` meaning unset. */
export interface RuleDraft {
  name: string;
  endpoint: string;
  mode: '' | 'plan' | 'normal';
  subagent: string;
  callKind: string;
  contextAbovePercent: number | null;
  spendTodayAboveUsd: number | null;
}

/** The draft for an existing rule, or an empty one. */
export function draftOf(rule: RoutingRule | null): RuleDraft {
  const when = rule?.when ?? {};
  return {
    name: rule?.name ?? '',
    endpoint: rule?.endpoint ?? '',
    mode: when.mode === 'plan' || when.mode === 'normal' ? when.mode : '',
    subagent: when.subagent ?? '',
    callKind: when.callKind ?? '',
    contextAbovePercent: when.contextAbovePercent ?? null,
    spendTodayAboveUsd: when.spendTodayAboveUsd ?? null,
  };
}

/** A rule ready to send: trimmed, unset conditions dropped, no `when` at all for a catch-all. */
export function makeRule(draft: RuleDraft): RoutingRule {
  const when: RoutingCondition = {};
  if (draft.mode) when.mode = draft.mode;
  if (draft.subagent.trim()) when.subagent = draft.subagent.trim();
  if (draft.callKind) when.callKind = draft.callKind;
  if (draft.contextAbovePercent !== null)
    when.contextAbovePercent = Math.min(100, Math.max(1, Math.round(draft.contextAbovePercent)));
  if (draft.spendTodayAboveUsd !== null) when.spendTodayAboveUsd = Math.max(0, draft.spendTodayAboveUsd);
  const rule: RoutingRule = { endpoint: draft.endpoint.trim() };
  if (draft.name.trim()) rule.name = draft.name.trim();
  if (Object.keys(when).length > 0) rule.when = when;
  return rule;
}

/** True when the rule has no conditions, so it catches every call. */
export function isCatchAll(rule: RoutingRule): boolean {
  const w = rule.when;
  return !w || (!w.mode && !w.subagent && !w.callKind && w.contextAbovePercent == null && w.spendTodayAboveUsd == null);
}

/** A compact, language-neutral form of a rule's conditions (the same form the terminal shows), or null for a catch-all. */
export function describeWhen(rule: RoutingRule): string | null {
  if (isCatchAll(rule)) return null;
  const w = rule.when ?? {};
  const parts: string[] = [];
  if (w.mode) parts.push('mode=' + w.mode);
  if (w.subagent) parts.push('subagent=' + w.subagent);
  if (w.callKind) parts.push('callKind=' + w.callKind);
  if (w.contextAbovePercent != null) parts.push('context>' + w.contextAbovePercent + '%');
  if (w.spendTodayAboveUsd != null) parts.push('spendToday>' + formatUsd(w.spendTodayAboveUsd));
  return parts.join(', ');
}

/** A rule's label: its name, or `rule N` (1-based), as notices and usage records show it. */
export function ruleLabel(rule: RoutingRule, index: number): string {
  return rule.name && rule.name.trim() ? rule.name.trim() : 'rule ' + (index + 1);
}

/** US dollars with cents; fractions of a cent keep four places. */
export function formatUsd(usd: number): string {
  return '$' + (usd !== 0 && Math.abs(usd) < 0.01 ? usd.toFixed(4) : usd.toFixed(2));
}

/** The problem with a draft as a message key (`routing.err*`), or null. */
export function validateDraft(draft: RuleDraft): string | null {
  if (!draft.endpoint.trim()) return 'routing.errEndpoint';
  if (draft.subagent.trim() && draft.subagent.split('|').every((p) => !p.trim())) return 'routing.errSubagent';
  return null;
}

/** The problem with a new profile name as a message key, or null. */
export function validateProfileName(name: string, profiles: readonly RoutingProfile[], except?: string): string | null {
  const trimmed = name.trim();
  if (!trimmed) return 'routing.errProfileName';
  const lower = trimmed.toLowerCase();
  if (profiles.some((p) => p.name.toLowerCase() === lower && p.name !== except)) return 'routing.errProfileDuplicate';
  return null;
}

/** A copy of `profiles` with `profile` replacing the one named `name`, or appended when there is none. */
export function putProfile(
  profiles: readonly RoutingProfile[],
  name: string | null,
  profile: RoutingProfile,
): RoutingProfile[] {
  const index = name === null ? -1 : profiles.findIndex((p) => p.name === name);
  const next = [...profiles];
  if (index < 0) next.push(profile);
  else next[index] = profile;
  return next;
}

/** The active profile after `removed` is deleted: unchanged unless it was the active one, which turns routing off. */
export function activeAfterRemove(active: string | null | undefined, removed: string): string | null {
  return active && active.toLowerCase() === removed.toLowerCase() ? null : (active ?? null);
}
