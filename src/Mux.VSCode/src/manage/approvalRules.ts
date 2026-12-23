/**
 * Pure helpers for the read-only approval rules list in the management tree. Free of any `vscode` dependency so
 * the presentation rules are unit-testable; editing happens in the dashboard, the desktop app, or `/permissions`.
 */

import { ApprovalRule, ApprovalRules } from '../api/types';

/** One row of the list: a rule, its 1-based position within its source, and whether it applies. */
export interface ApprovalRuleRow {
    /** The rule's label, for example `allow run_process` or `hard deny run_process`. */
    label: string;

    /** The pattern, or empty when the rule matches every call of the tool. */
    pattern: string;

    /** `user` or `project`. */
    source: 'user' | 'project';

    /** The rule's 1-based position within its source. */
    position: number;

    /** False for a project allow rule skipped because the project is not trusted. */
    applied: boolean;

    /** The rule's note, or empty. */
    description: string;
}

/** The action word a rule shows: `allow`, `ask`, `deny`, or `hard deny`. */
export function actionWord(rule: Pick<ApprovalRule, 'action' | 'hard'>): string {
    if (rule.action === 'deny') return rule.hard ? 'hard deny' : 'deny';
    return rule.action === 'allow' ? 'allow' : 'ask';
}

/**
 * The rows of the list in evaluation order: the user's rules, then the project's (a later rule wins a tie).
 *
 * @param rules The server's answer; null or missing lists yield no rows.
 * @returns The rows.
 */
export function approvalRuleRows(rules: Partial<ApprovalRules> | null | undefined): ApprovalRuleRow[] {
    const row = (rule: ApprovalRule, index: number, source: 'user' | 'project'): ApprovalRuleRow => ({
        label: `${actionWord(rule)} ${rule.tool || '*'}`,
        pattern: rule.pattern ?? '',
        source,
        position: index + 1,
        applied: source === 'user' || rule.applied !== false,
        description: rule.description ?? '',
    });
    return [
        ...(rules?.rules ?? []).map((r, i) => row(r, i, 'user')),
        ...(rules?.projectRules ?? []).map((r, i) => row(r, i, 'project')),
    ];
}
