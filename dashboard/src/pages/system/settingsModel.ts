import type { SettingsFieldInfo } from '../../api';
import { buildPatch, type DraftValue, type FieldProblem, type SettingsPatch } from '../../lib/settingsForm';

/** The Settings page's tabs: one per server section, plus Web search (its own routes). */
export const SETTINGS_TABS = ['general', 'context', 'rest', 'telemetry', 'observability', 'cloud', 'search'] as const;
export type SettingsTab = (typeof SETTINGS_TABS)[number];

/** The one remote-specific control (parity rule): shown in the Mux Cloud panel, not in the generic field grid. */
export const REMOTE_APPROVAL_PATH = 'cloud.allowRemoteToolApproval';

/** Groups inside the long General section, by field path. Paths not listed fall into `other`. */
const GENERAL_GROUPS: Record<string, string[]> = {
  runs: [
    'defaultApprovalPolicy',
    'toolAutoApproveSeconds',
    'defaultEnqueueBehavior',
    'maxAgentIterations',
    'maxConcurrency',
    'maxTokenBudget',
    'toolTimeoutMs',
    'processTimeoutMs',
    'taskPlanningEnabled',
    'taskParallelismEnabled',
    'repetitionGuardEnabled',
  ],
  conversation: [
    'autoCompactEnabled',
    'compactionStrategy',
    'compactionPreserveTurns',
    'contextWarningThresholdPercent',
    'contextWindowSafetyMarginPercent',
    'tokenEstimationRatio',
    'systemPromptPath',
    'projectInstructionsEnabled',
    'projectInstructionsMaxBytes',
    'memoryEnabled',
    'memoryMaxBytes',
  ],
  skills: [
    'skillsEnabled',
    'skillsDirectory',
    'skillRefreshIntervalSeconds',
    'projectSkillsEnabled',
    'skillListingMode',
  ],
  processes: ['backgroundProcessMaxConcurrent', 'backgroundProcessOutputBytes'],
  verify: ['verify.command', 'verify.maxAttempts', 'verify.timeoutMs', 'verify.outputBytes'],
  update: ['update.autoCheck'],
};

export const GENERAL_GROUP_ORDER = [
  'runs',
  'verify',
  'conversation',
  'skills',
  'processes',
  'update',
  'other',
] as const;

/** Catalog keys of the General groups' titles. */
export const GROUP_TITLES: Record<string, string> = {
  runs: 'settings.groupRuns',
  conversation: 'settings.groupConversation',
  skills: 'settings.groupSkills',
  processes: 'settings.groupProcesses',
  verify: 'settings.groupVerify',
  update: 'settings.groupUpdate',
  other: 'settings.groupOther',
};

/** Catalog keys of each tab's one-line description. */
export const TAB_HINTS: Record<string, string> = {
  general: 'settings.hintGeneral',
  context: 'settings.hintContext',
  rest: 'settings.hintRest',
  telemetry: 'settings.hintTelemetry',
  observability: 'settings.hintObservability',
  cloud: 'settings.hintCloud',
  search: 'settings.hintSearch',
};

/** A titled set of fields on one tab. `group` is a GROUP_TITLES id, or null for none. */
export interface FieldGroup {
  group: string | null;
  fields: SettingsFieldInfo[];
}

/** The tab a field belongs to; unknown sections land on General so a new server field is never hidden. */
export function tabOf(field: SettingsFieldInfo): SettingsTab {
  return (SETTINGS_TABS as readonly string[]).includes(field.section) && field.section !== 'search'
    ? (field.section as SettingsTab)
    : 'general';
}

/** The fields shown on a tab, in groups, in the server's order. The remote approval switch is left out. */
export function groupsFor(fields: SettingsFieldInfo[], tab: SettingsTab): FieldGroup[] {
  const own = fields.filter((f) => tabOf(f) === tab && f.path !== REMOTE_APPROVAL_PATH);
  if (tab !== 'general') return own.length ? [{ group: null, fields: own }] : [];
  const groups: FieldGroup[] = [];
  for (const id of GENERAL_GROUP_ORDER) {
    const members =
      id === 'other'
        ? own.filter((f) => !Object.values(GENERAL_GROUPS).some((paths) => paths.includes(f.path)))
        : own.filter((f) => GENERAL_GROUPS[id].includes(f.path));
    if (members.length) groups.push({ group: id, fields: members });
  }
  return groups;
}

/** Draft values from the field list itself (`value` carries the current setting; secrets read `(set)`). */
export function draftFromFields(fields: SettingsFieldInfo[]): Record<string, DraftValue> {
  const draft: Record<string, DraftValue> = {};
  for (const field of fields) {
    if (field.secret) draft[field.path] = '';
    else if (field.type === 'boolean') draft[field.path] = field.value === true;
    else if (field.type === 'stringList')
      draft[field.path] = Array.isArray(field.value) ? field.value.map(String).join('\n') : '';
    else draft[field.path] = field.value === null || field.value === undefined ? '' : String(field.value);
  }
  return draft;
}

/** Whether a secret field holds a value: `secretSet` when the server sends it, else its masked `(set)` value. */
export function secretIsSet(field: SettingsFieldInfo): boolean {
  return field.secretSet === true || (field.secretSet == null && field.value === '(set)');
}

function writePath(root: Record<string, unknown>, path: string, value: unknown): void {
  const segments = path.split('.');
  let node = root;
  for (const segment of segments.slice(0, -1)) {
    if (typeof node[segment] !== 'object' || node[segment] === null) node[segment] = {};
    node = node[segment] as Record<string, unknown>;
  }
  node[segments[segments.length - 1]] = value;
}

function parseNumber(field: SettingsFieldInfo, text: string): { value?: number; problem?: FieldProblem } {
  const trimmed = text.trim();
  const value = trimmed === '' ? NaN : Number(trimmed);
  if (!Number.isFinite(value)) return { problem: { key: 'Number' } };
  const min = field.minimum ?? -Number.MAX_VALUE;
  const max = field.maximum ?? Number.MAX_VALUE;
  if (value < min || value > max) return { problem: { key: 'OutOfRange', values: { min, max } } };
  return { value };
}

/**
 * The PATCH body for what changed. `lib/settingsForm.buildPatch` handles every type but `number` (fractional
 * values, which it would send as text), so number fields are parsed here.
 */
export function settingsPatch(
  fields: SettingsFieldInfo[],
  initial: Record<string, DraftValue>,
  draft: Record<string, DraftValue>,
): SettingsPatch {
  const numbers = fields.filter((f) => f.type === 'number');
  const result = buildPatch(
    fields.filter((f) => f.type !== 'number'),
    initial,
    draft,
  );
  for (const field of numbers) {
    if (field.envOverridden) continue;
    const value = draft[field.path];
    if (value === undefined || value === initial[field.path]) continue;
    const parsed = parseNumber(field, String(value));
    if (parsed.problem) {
      result.problems[field.path] = parsed.problem;
      continue;
    }
    writePath(result.patch, field.path, parsed.value);
    result.changed.push(field.path);
  }
  return result;
}

/** How many fields on each tab changed or are invalid, for the tab badges. */
export function changesByTab(fields: SettingsFieldInfo[], patch: SettingsPatch): Partial<Record<SettingsTab, number>> {
  const counts: Partial<Record<SettingsTab, number>> = {};
  for (const path of [...patch.changed, ...Object.keys(patch.problems)]) {
    const field = fields.find((f) => f.path === path);
    if (!field) continue;
    const tab = tabOf(field);
    counts[tab] = (counts[tab] ?? 0) + 1;
  }
  return counts;
}

/**
 * After a save, keep the user's unsaved edits to fields that did not change on the server, and take the server's
 * values for everything else.
 */
export function rebaseDraft(
  previousInitial: Record<string, DraftValue>,
  previousDraft: Record<string, DraftValue>,
  nextInitial: Record<string, DraftValue>,
  saved: string[],
): Record<string, DraftValue> {
  const next = { ...nextInitial };
  for (const [path, value] of Object.entries(previousDraft)) {
    if (saved.includes(path)) continue;
    if (value !== previousInitial[path] && path in next) next[path] = value;
  }
  return next;
}

/** The catalog key of a field's help text, under the dynamic `settings.fields.` prefix. */
export function hintKey(path: string): string {
  return 'settings.fields.' + path.replace(/\./g, '_') + '_hint';
}
