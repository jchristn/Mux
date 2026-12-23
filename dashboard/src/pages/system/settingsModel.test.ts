import { describe, expect, it } from 'vitest';
import type { SettingsFieldInfo } from '../../api';
import { en } from '../../i18n/catalog';
import { labelKey } from '../../lib/settingsForm';
import {
  changesByTab,
  draftFromFields,
  groupsFor,
  hintKey,
  rebaseDraft,
  REMOTE_APPROVAL_PATH,
  secretIsSet,
  settingsPatch,
  tabOf,
} from './settingsModel';

function field(path: string, extra: Partial<SettingsFieldInfo> = {}): SettingsFieldInfo {
  return {
    path,
    section: path.includes('.') ? path.split('.')[0] : 'general',
    type: 'string',
    applyMode: 'live',
    restartRequired: false,
    pendingRestart: false,
    secret: false,
    value: null,
    default: null,
    allowedValues: [],
    format: 'any',
    envOverridden: false,
    description: '',
    ...extra,
  };
}

const FIELDS: SettingsFieldInfo[] = [
  field('defaultApprovalPolicy', { type: 'enum', allowedValues: ['ask', 'deny'], value: 'ask' }),
  field('maxAgentIterations', { type: 'integer', minimum: 1, maximum: 1024, value: 256 }),
  field('tokenEstimationRatio', { type: 'number', minimum: 2, maximum: 6, value: 3.5 }),
  field('ignoreCertErrors', { type: 'boolean', value: false }),
  field('futureSetting', { value: 'x' }),
  field('context.inlineContextWindowFraction', { type: 'number', minimum: 0.05, maximum: 0.9, value: 0.25 }),
  field('rest.apiKey', { secret: true, value: '(set)', format: 'key', applyMode: 'restart' }),
  field('rest.allowedOrigins', { type: 'stringList', format: 'url', value: ['https://a.example'] }),
  field('observability.serviceName', { format: 'notBlank', value: 'mux', envOverridden: true }),
  field(REMOTE_APPROVAL_PATH, { type: 'boolean', value: true }),
  field('cloud.heartbeatSeconds', { type: 'integer', minimum: 5, maximum: 300, value: 20 }),
];

describe('settings model', () => {
  it('puts fields on their section tab and unknown sections on General', () => {
    expect(tabOf(FIELDS[0])).toBe('general');
    expect(tabOf(FIELDS[6])).toBe('rest');
    expect(tabOf(field('x', { section: 'brandNew' }))).toBe('general');
  });

  it('groups General and keeps unknown fields visible under Other', () => {
    const groups = groupsFor(FIELDS, 'general');
    expect(groups.map((g) => g.group)).toEqual(['runs', 'conversation', 'other']);
    expect(groups[2].fields.map((f) => f.path)).toEqual(['ignoreCertErrors', 'futureSetting']);
  });

  it('puts the verify fields in their own General group, after runs, with labels in every language', () => {
    const verify = [
      field('verify.command', { value: 'dotnet test' }),
      field('verify.maxAttempts', { type: 'integer', minimum: 0, maximum: 10, value: 2 }),
      field('verify.timeoutMs', { type: 'integer', minimum: 1000, maximum: 3600000, value: 600000 }),
      field('verify.outputBytes', { type: 'integer', minimum: 1024, maximum: 1048576, value: 16384 }),
    ];
    for (const f of verify) expect(tabOf(f)).toBe('general');
    const groups = groupsFor([...FIELDS, ...verify], 'general');
    expect(groups.map((g) => g.group)).toEqual(['runs', 'verify', 'conversation', 'other']);
    expect(groups[1].fields.map((f) => f.path)).toEqual(verify.map((f) => f.path));
    const fields = en.settings.fields as Record<string, string>;
    for (const f of verify) {
      expect(fields[labelKey(f.path).replace('settings.fields.', '')]).toBeTruthy();
      expect(fields[hintKey(f.path).replace('settings.fields.', '')]).toBeTruthy();
    }
    expect(en.settings.groupVerify).toBe('Verify command');
  });

  it('puts update.autoCheck in its own Updates group, before Other, labeled', () => {
    const update = field('update.autoCheck', { value: 'auto', allowedValues: ['auto', 'on', 'off'] });
    expect(tabOf(update)).toBe('general');
    const groups = groupsFor([...FIELDS, update], 'general');
    expect(groups.map((g) => g.group)).toEqual(['runs', 'conversation', 'update', 'other']);
    expect(groups[2].fields.map((f) => f.path)).toEqual(['update.autoCheck']);
    const fields = en.settings.fields as Record<string, string>;
    expect(fields[labelKey(update.path).replace('settings.fields.', '')]).toBe('Check for updates');
    expect(fields[hintKey(update.path).replace('settings.fields.', '')]).toContain('MUX_NO_UPDATE');
    expect(en.settings.groupUpdate).toBe('Updates');
  });

  it('leaves the remote approval switch out of the Mux Cloud grid', () => {
    expect(groupsFor(FIELDS, 'cloud')[0].fields.map((f) => f.path)).toEqual(['cloud.heartbeatSeconds']);
    expect(groupsFor(FIELDS, 'search')).toEqual([]);
  });

  it('drafts from the field values, secrets empty', () => {
    const draft = draftFromFields(FIELDS);
    expect(draft['rest.apiKey']).toBe('');
    expect(draft.ignoreCertErrors).toBe(false);
    expect(draft['rest.allowedOrigins']).toBe('https://a.example');
    expect(draft.tokenEstimationRatio).toBe('3.5');
    expect(secretIsSet(FIELDS[6])).toBe(true);
    expect(secretIsSet(field('k', { secret: true, value: '', secretSet: null }))).toBe(false);
  });

  it('patches only changed fields, nested by path, with numbers as numbers', () => {
    const initial = draftFromFields(FIELDS);
    const draft = {
      ...initial,
      maxAgentIterations: '300',
      tokenEstimationRatio: '4.25',
      'context.inlineContextWindowFraction': '0.5',
      'rest.apiKey': 'new-key',
      'observability.serviceName': 'ignored',
    };
    const result = settingsPatch(FIELDS, initial, draft);
    expect(result.problems).toEqual({});
    expect(result.patch).toEqual({
      maxAgentIterations: 300,
      tokenEstimationRatio: 4.25,
      context: { inlineContextWindowFraction: 0.5 },
      rest: { apiKey: 'new-key' },
    });
    expect(changesByTab(FIELDS, result)).toEqual({ general: 2, context: 1, rest: 1 });
  });

  it('reports range and number problems', () => {
    const initial = draftFromFields(FIELDS);
    const result = settingsPatch(FIELDS, initial, {
      ...initial,
      tokenEstimationRatio: '9',
      maxAgentIterations: '0',
      'context.inlineContextWindowFraction': 'abc',
    });
    expect(result.problems.tokenEstimationRatio).toEqual({ key: 'OutOfRange', values: { min: 2, max: 6 } });
    expect(result.problems.maxAgentIterations.key).toBe('OutOfRange');
    expect(result.problems['context.inlineContextWindowFraction'].key).toBe('Number');
    expect(result.changed).toEqual([]);
  });

  it('keeps unsaved edits to other fields after a partial save', () => {
    const before = { a: 'x', b: 'y', c: true };
    const draft = { a: 'edited', b: 'y', c: true };
    expect(rebaseDraft(before, draft, { a: 'x', b: 'server', c: false }, ['c'])).toEqual({
      a: 'edited',
      b: 'server',
      c: false,
    });
  });

  it('has an English label and hint for every field the server describes', () => {
    const fields = en.settings.fields as Record<string, string>;
    for (const path of [
      'defaultApprovalPolicy',
      'context.largeFileMode',
      'rest.requestHistory.maxBodyBytes',
      'observability.traceSamplingRatio',
      'cloud.allowInvalidCertificates',
    ]) {
      expect(fields[labelKey(path).replace('settings.fields.', '')]).toBeTruthy();
      expect(fields[hintKey(path).replace('settings.fields.', '')]).toBeTruthy();
    }
  });
});
