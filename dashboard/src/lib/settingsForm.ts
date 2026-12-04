import { ApiError } from '../api/ApiError';
import type { SettingsFieldError, SettingsFieldInfo } from '../types';

/**
 * Form logic for the Server settings page (REST_API.md "Runtime settings"). Pure functions shared with tests: draft
 * values per field, client-side validation that mirrors the server, the minimal update body, and server field errors.
 */

/** What an input holds: text for most fields, a flag for booleans. Secrets start empty (empty keeps the secret). */
export type DraftValue = string | boolean;

/** A validation problem: a catalog key under `settings.fieldErrors` plus interpolation values. */
export interface FieldProblem {
  key: string;
  values?: Record<string, string | number>;
}

/** The result of comparing the form with the loaded settings. */
export interface SettingsPatch {
  /** Update body in the shape of the settings object; only changed fields. */
  patch: Record<string, unknown>;
  /** Paths whose draft is invalid. */
  problems: Record<string, FieldProblem>;
  /** Paths that changed. */
  changed: string[];
}

export interface SettingsSection {
  section: string;
  fields: SettingsFieldInfo[];
}

const SERVER_CODES = [
  'Required',
  'OutOfRange',
  'InvalidType',
  'InvalidValue',
  'EnvironmentOverridden',
  'UnknownSetting',
];

/** Catalog key for a field's label: `settings.fields.auth_accessTokenMinutes`. */
export function labelKey(path: string): string {
  return 'settings.fields.' + path.replace(/\./g, '_');
}

/** A value at a dotted path, matching names without regard to case. */
export function readPath(root: unknown, path: string): unknown {
  let node: unknown = root;
  for (const segment of path.split('.')) {
    if (node === null || typeof node !== 'object' || Array.isArray(node)) return undefined;
    const entry = Object.entries(node as Record<string, unknown>).find(
      ([key]) => key.toLowerCase() === segment.toLowerCase(),
    );
    node = entry ? entry[1] : undefined;
  }
  return node;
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

/** Fields grouped by section, keeping the server's order. */
export function groupBySection(fields: SettingsFieldInfo[]): SettingsSection[] {
  const groups: SettingsSection[] = [];
  for (const field of fields) {
    let group = groups.find((g) => g.section === field.section);
    if (!group) {
      group = { section: field.section, fields: [] };
      groups.push(group);
    }
    group.fields.push(field);
  }
  return groups;
}

/** The input value for a field's current setting. */
export function toDraft(field: SettingsFieldInfo, value: unknown): DraftValue {
  if (field.secret) return '';
  if (field.type === 'boolean') return value === true;
  if (field.type === 'stringList') return Array.isArray(value) ? value.map(String).join('\n') : '';
  if (field.type === 'syslogServerList') {
    if (!Array.isArray(value)) return '';
    return value
      .map((s) => {
        const entry = s as { hostname?: string; port?: number };
        return (entry.hostname ?? '') + ':' + (entry.port ?? '');
      })
      .join('\n');
  }
  return value === null || value === undefined ? '' : String(value);
}

/** Draft values for every field. */
export function initialDraft(fields: SettingsFieldInfo[], settings: unknown): Record<string, DraftValue> {
  const draft: Record<string, DraftValue> = {};
  for (const field of fields) draft[field.path] = toDraft(field, readPath(settings, field.path));
  return draft;
}

function formatProblem(format: string | undefined, text: string): FieldProblem | null {
  switch (format) {
    case 'url': {
      try {
        const url = new URL(text.trim());
        return url.protocol === 'http:' || url.protocol === 'https:' ? null : { key: 'Url' };
      } catch {
        return { key: 'Url' };
      }
    }
    case 'email': {
      const email = text.trim();
      const at = email.indexOf('@');
      return at > 0 && at === email.lastIndexOf('@') && at < email.length - 1 && !/\s/.test(email)
        ? null
        : { key: 'Email' };
    }
    case 'hostname':
      return /[\s/]/.test(text.trim()) ? { key: 'Hostname' } : null;
    case 'signingKey':
      return text.length < 32 ? { key: 'SigningKey' } : null;
    default:
      return null;
  }
}

/** Parse and validate a draft the way the server does. */
export function parseDraft(field: SettingsFieldInfo, draft: DraftValue): { value?: unknown; problem?: FieldProblem } {
  if (field.type === 'boolean') return { value: draft === true };
  const text = typeof draft === 'string' ? draft : String(draft);
  switch (field.type) {
    case 'integer': {
      if (!/^-?\d+$/.test(text.trim())) return { problem: { key: 'Integer' } };
      const value = Number(text.trim());
      const min = field.minimum ?? Number.MIN_SAFE_INTEGER;
      const max = field.maximum ?? Number.MAX_SAFE_INTEGER;
      if (value < min || value > max) return { problem: { key: 'OutOfRange', values: { min, max } } };
      return { value };
    }
    case 'number': {
      const value = Number(text.trim());
      if (!text.trim() || !Number.isFinite(value)) return { problem: { key: 'Number' } };
      const min = field.minimum ?? -Number.MAX_VALUE;
      const max = field.maximum ?? Number.MAX_VALUE;
      if (value < min || value > max) return { problem: { key: 'OutOfRange', values: { min, max } } };
      return { value };
    }
    case 'enum':
      return (field.allowedValues ?? []).includes(text) ? { value: text } : { problem: { key: 'InvalidValue' } };
    case 'stringList': {
      const items = text
        .split('\n')
        .map((line) => line.trim())
        .filter((line) => line.length > 0);
      for (const item of items) {
        const problem = formatProblem(field.format, item);
        if (problem) return { problem };
      }
      return { value: items };
    }
    case 'syslogServerList': {
      const servers: { hostname: string; port: number }[] = [];
      for (const line of text.split('\n').map((l) => l.trim())) {
        if (!line) continue;
        const colon = line.lastIndexOf(':');
        const hostname = colon > 0 ? line.slice(0, colon).trim() : '';
        const port = colon > 0 ? Number(line.slice(colon + 1)) : NaN;
        if (!hostname || /\s/.test(hostname) || !Number.isInteger(port) || port < 1 || port > 65535)
          return { problem: { key: 'Syslog' } };
        servers.push({ hostname, port });
      }
      return { value: servers };
    }
    default: {
      if (field.format && field.format !== 'any' && !text.trim()) return { problem: { key: 'Required' } };
      const problem = formatProblem(field.format, text);
      return problem ? { problem } : { value: text.trim() };
    }
  }
}

/**
 * The update body for what changed. Environment-overridden fields are never sent; a secret is sent only when a new
 * value was typed.
 */
export function buildPatch(
  fields: SettingsFieldInfo[],
  initial: Record<string, DraftValue>,
  draft: Record<string, DraftValue>,
): SettingsPatch {
  const result: SettingsPatch = { patch: {}, problems: {}, changed: [] };
  for (const field of fields) {
    if (field.envOverridden) continue;
    const value = draft[field.path];
    if (value === undefined || value === initial[field.path]) continue;
    if (field.secret && value === '') continue;
    const parsed = parseDraft(field, value);
    if (parsed.problem) {
      result.problems[field.path] = parsed.problem;
      continue;
    }
    writePath(result.patch, field.path, parsed.value);
    result.changed.push(field.path);
  }
  return result;
}

/** Per-field problems from a 400 ValidationFailed answer, keyed by path. */
export function serverProblems(error: unknown, fields: SettingsFieldInfo[]): Record<string, FieldProblem> {
  if (!(error instanceof ApiError) || error.status !== 400) return {};
  const body = error.body as { errors?: SettingsFieldError[] } | null;
  const problems: Record<string, FieldProblem> = {};
  for (const entry of body?.errors ?? []) {
    const field = fields.find((f) => f.path.toLowerCase() === entry.field.toLowerCase());
    const key = SERVER_CODES.includes(entry.code) ? entry.code : 'InvalidValue';
    const values = key === 'OutOfRange' && field ? { min: field.minimum ?? 0, max: field.maximum ?? 0 } : undefined;
    problems[field ? field.path : entry.field] = { key, values };
  }
  return problems;
}
