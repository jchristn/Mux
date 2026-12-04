/**
 * Pure form logic for the Configure pages: argument lists, environment lines, keyboard chords, and the request bodies
 * for MCP servers, subagents, hooks, and commands. Validation returns catalog keys (one per invalid field).
 */
import type { CustomCommandDto, McpServerDto, PromptProfileDto, SubagentDto } from '../../api/types';
import type { HookRecord } from '../../api/pending/config';

/** Field name to catalog key of its problem. */
export type Problems = Record<string, string>;

// ---------- Arguments and environment ----------

/**
 * Split a command line into arguments: whitespace separates, single or double quotes group (quotes removed), and a
 * backslash escapes the next character outside single quotes.
 */
export function splitArgs(text: string): string[] {
  const out: string[] = [];
  let current = '';
  let quote: string | null = null;
  let has = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (quote) {
      if (c === quote) quote = null;
      else if (c === '\\' && quote === '"' && i + 1 < text.length) current += text[++i];
      else current += c;
    } else if (c === '"' || c === "'") {
      quote = c;
      has = true;
    } else if (c === '\\' && i + 1 < text.length) {
      current += text[++i];
      has = true;
    } else if (/\s/.test(c)) {
      if (has || current) out.push(current);
      current = '';
      has = false;
    } else {
      current += c;
    }
  }
  if (has || current) out.push(current);
  return out;
}

/** Join arguments back into one editable line, quoting those that contain whitespace, quotes, or nothing. */
export function joinArgs(args: string[] | null | undefined): string {
  return (args ?? [])
    .map((a) => (a === '' || /[\s"'\\]/.test(a) ? '"' + a.replace(/(["\\])/g, '\\$1') + '"' : a))
    .join(' ');
}

/** One `KEY=VALUE` per non-blank line, trimmed. */
export function parseEnvLines(text: string): string[] {
  return text
    .split('\n')
    .map((line) => line.trim())
    .filter((line) => line.length > 0);
}

/** The first environment line that is not `KEY=VALUE` with a non-empty key, or null. */
export function invalidEnvLine(lines: string[]): string | null {
  return lines.find((line) => !/^[A-Za-z_][A-Za-z0-9_.]*=/.test(line)) ?? null;
}

// ---------- Keyboard chords ----------

export interface Chord {
  ctrl: boolean;
  alt: boolean;
  shift: boolean;
  /** The main key, or '' for unbound. */
  key: string;
}

/** Keys a chord can end in: letters, digits, function keys, and named keys (the terminal's vocabulary). */
export const CHORD_KEYS: string[] = [
  ...'abcdefghijklmnopqrstuvwxyz'.split(''),
  ...'0123456789'.split(''),
  ...Array.from({ length: 12 }, (_, i) => 'f' + (i + 1)),
  'enter',
  'escape',
  'space',
  'tab',
  'backspace',
  'delete',
  'insert',
  'home',
  'end',
  'pageup',
  'pagedown',
  'up',
  'down',
  'left',
  'right',
];

/** Parse `ctrl+shift+k` (case-insensitive, `control` accepted) into its parts. */
export function parseChord(chord: string | null | undefined): Chord {
  const result: Chord = { ctrl: false, alt: false, shift: false, key: '' };
  for (const raw of (chord ?? '').toLowerCase().split('+')) {
    const part = raw.trim();
    if (part === 'ctrl' || part === 'control') result.ctrl = true;
    else if (part === 'alt') result.alt = true;
    else if (part === 'shift') result.shift = true;
    else if (part) result.key = part;
  }
  return result;
}

/** Build the canonical chord text: modifiers in ctrl, alt, shift order, then the key; '' when no key. */
export function buildChord(chord: Chord): string {
  if (!chord.key) return '';
  const parts: string[] = [];
  if (chord.ctrl) parts.push('ctrl');
  if (chord.alt) parts.push('alt');
  if (chord.shift) parts.push('shift');
  parts.push(chord.key);
  return parts.join('+');
}

// ---------- MCP servers ----------

export const MCP_TRANSPORTS = ['stdio', 'http'] as const;
export const MCP_AUTH_TYPES = ['none', 'bearer', 'apikey'] as const;

export interface McpForm {
  name: string;
  transport: string;
  command: string;
  args: string;
  env: string;
  url: string;
  mcpPath: string;
  authType: string;
  authHeader: string;
  /** Typed secret; empty keeps the stored one. */
  authSecret: string;
}

export function blankMcp(): McpForm {
  return {
    name: '',
    transport: 'stdio',
    command: '',
    args: '',
    env: '',
    url: '',
    mcpPath: '/mcp',
    authType: 'none',
    authHeader: '',
    authSecret: '',
  };
}

export function mcpToForm(s: McpServerDto): McpForm {
  return {
    name: s.name,
    transport: s.transport || 'stdio',
    command: s.command ?? '',
    args: joinArgs(s.args),
    env: (s.env ?? []).join('\n'),
    url: s.url ?? '',
    mcpPath: s.mcpPath ?? '/mcp',
    authType: s.authType || 'none',
    authHeader: s.authHeader ?? '',
    authSecret: '',
  };
}

export function validateMcp(f: McpForm): Problems {
  const p: Problems = {};
  if (!f.name.trim()) p.name = 'errors.detail.Required';
  if (f.transport === 'stdio') {
    if (!f.command.trim()) p.command = 'errors.detail.Required';
    if (invalidEnvLine(parseEnvLines(f.env))) p.env = 'mcp.envInvalid';
  } else {
    if (!f.url.trim()) p.url = 'errors.detail.Required';
    else if (!/^https?:\/\/\S+$/i.test(f.url.trim())) p.url = 'mcp.urlInvalid';
    if (f.authType === 'apikey' && !f.authHeader.trim()) p.authHeader = 'errors.detail.Required';
  }
  return p;
}

/** The full record body (MCP servers save with PUT). The secret is sent only when typed. */
export function mcpBody(f: McpForm): Partial<McpServerDto> {
  const stdio = f.transport === 'stdio';
  const body: Partial<McpServerDto> = {
    name: f.name.trim(),
    transport: f.transport,
    command: stdio ? f.command.trim() : null,
    args: stdio ? splitArgs(f.args) : [],
    env: stdio ? parseEnvLines(f.env) : [],
    url: stdio ? null : f.url.trim(),
    mcpPath: stdio ? null : f.mcpPath.trim() || '/mcp',
    authType: stdio ? 'none' : f.authType,
    authHeader: !stdio && f.authType === 'apikey' ? f.authHeader.trim() : null,
  };
  if (!stdio && f.authType !== 'none' && f.authSecret) body.authSecret = f.authSecret;
  return body;
}

/** What the table shows as the server's target: the URL, or the command line. */
export function mcpTarget(s: McpServerDto): string {
  if (s.transport !== 'http') return [s.command ?? '', joinArgs(s.args)].join(' ').trim();
  const path = s.mcpPath && s.mcpPath !== '/' ? '/' + s.mcpPath.replace(/^\/+/, '') : '';
  return (s.url ?? '').replace(/\/+$/, '') + path;
}

// ---------- Prompt profiles ----------

export interface PromptForm {
  name: string;
  isActive: boolean;
  systemPrompt: string;
  toolsDisabledPrompt: string;
  compactionPrompt: string;
}

export function promptToForm(p: PromptProfileDto | null): PromptForm {
  return {
    name: p?.name ?? '',
    isActive: p?.isActive ?? false,
    systemPrompt: p?.systemPrompt ?? '',
    toolsDisabledPrompt: p?.toolsDisabledPrompt ?? '',
    compactionPrompt: p?.compactionPrompt ?? '',
  };
}

export function promptBody(f: PromptForm): Partial<PromptProfileDto> {
  return { ...f, name: f.name.trim() };
}

// ---------- Subagents ----------

/** Built-in tools a subagent can be limited to (the tool registry's names). */
export const TOOL_NAMES = [
  'read_file',
  'write_file',
  'edit_file',
  'multi_edit',
  'delete_file',
  'file_metadata',
  'list_directory',
  'manage_directory',
  'glob',
  'grep',
  'run_process',
  'web_retrieve',
  'web_search',
];

export const ISOLATIONS = ['', 'none', 'worktree'] as const;

export interface SubagentForm {
  name: string;
  description: string;
  systemPrompt: string;
  endpointName: string;
  allowedTools: string[];
  maxIterations: number | null;
  isolation: string;
}

export function subagentToForm(s: SubagentDto | null): SubagentForm {
  return {
    name: s?.name ?? '',
    description: s?.description ?? '',
    systemPrompt: s?.systemPrompt ?? '',
    endpointName: s?.endpointName ?? '',
    allowedTools: [...(s?.allowedTools ?? [])],
    maxIterations: s?.maxIterations ?? null,
    isolation: s?.isolation ?? '',
  };
}

export function validateSubagent(f: SubagentForm): Problems {
  const p: Problems = {};
  if (!f.name.trim()) p.name = 'errors.detail.Required';
  else if (!/^[A-Za-z0-9][A-Za-z0-9._-]*$/.test(f.name.trim())) p.name = 'subagents.nameInvalid';
  if (!f.systemPrompt.trim()) p.systemPrompt = 'errors.detail.Required';
  if (f.maxIterations !== null && (!Number.isInteger(f.maxIterations) || f.maxIterations < 1)) p.maxIterations = 'subagents.iterationsInvalid';
  return p;
}

export function subagentBody(f: SubagentForm): Partial<SubagentDto> {
  return {
    name: f.name.trim(),
    description: f.description.trim(),
    systemPrompt: f.systemPrompt,
    endpointName: f.endpointName.trim() || null,
    allowedTools: f.allowedTools,
    maxIterations: f.maxIterations,
    isolation: f.isolation || null,
  };
}

// ---------- Hooks and commands ----------

export const HOOK_EVENTS = ['session-start', 'user-prompt-submit', 'session-end', 'pre-tool-use', 'post-tool-use', 'stop'];

/** Events whose hooks receive a tool name and can filter on it. */
export const isToolEvent = (event: string) => event === 'pre-tool-use' || event === 'post-tool-use';

export interface HookForm {
  name: string;
  event: string;
  matcher: string;
  command: string;
  args: string;
  blocking: boolean;
  timeoutMs: number | null;
}

export function hookToForm(h: HookRecord | null): HookForm {
  return {
    name: h?.name ?? '',
    event: h?.event ?? 'session-start',
    matcher: h?.matcher ?? '',
    command: h?.command ?? '',
    args: joinArgs(h?.args),
    blocking: h?.blocking ?? false,
    timeoutMs: h?.timeoutMs ?? 15000,
  };
}

const validTimeout = (ms: number | null) => ms !== null && Number.isInteger(ms) && ms >= 1;

export function validateHook(f: HookForm): Problems {
  const p: Problems = {};
  if (!f.command.trim()) p.command = 'errors.detail.Required';
  if (!validTimeout(f.timeoutMs)) p.timeoutMs = 'hooks.timeoutInvalid';
  return p;
}

export function hookBody(f: HookForm): Partial<HookRecord> {
  return {
    name: f.name.trim(),
    event: f.event,
    matcher: isToolEvent(f.event) ? f.matcher.trim() : '',
    command: f.command.trim(),
    args: splitArgs(f.args),
    blocking: f.blocking,
    timeoutMs: f.timeoutMs ?? 15000,
  };
}

export interface CommandForm {
  name: string;
  description: string;
  command: string;
  args: string;
  timeoutMs: number | null;
}

export function commandToForm(c: CustomCommandDto | null): CommandForm {
  return {
    name: c?.name ?? '',
    description: c?.description ?? '',
    command: c?.command ?? '',
    args: joinArgs(c?.args),
    timeoutMs: c?.timeoutMs ?? 30000,
  };
}

export function validateCommand(f: CommandForm): Problems {
  const p: Problems = {};
  const name = f.name.trim().replace(/^\//, '');
  if (!name) p.name = 'errors.detail.Required';
  else if (!/^[A-Za-z0-9][A-Za-z0-9_-]*$/.test(name)) p.name = 'commands.nameInvalid';
  if (!f.command.trim()) p.command = 'errors.detail.Required';
  if (!validTimeout(f.timeoutMs)) p.timeoutMs = 'commands.timeoutInvalid';
  return p;
}

export function commandBody(f: CommandForm): Partial<CustomCommandDto> {
  return {
    name: f.name.trim().replace(/^\//, ''),
    description: f.description.trim(),
    command: f.command.trim(),
    args: splitArgs(f.args),
    timeoutMs: f.timeoutMs ?? 30000,
  };
}

/** A copy's name: `name-copy`, or `name-copy-2` and up when taken. */
export function copyName(name: string, taken: string[]): string {
  const base = name + '-copy';
  if (!taken.includes(base)) return base;
  for (let i = 2; ; i++) if (!taken.includes(base + '-' + i)) return base + '-' + i;
}
