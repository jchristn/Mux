/**
 * Chat slash commands: the built-in commands the page handles itself, completion over built-ins, skills, and custom
 * commands (ported from Mux.VSCode/dashboard/chat/slash-completion.js), and `@` file mention detection.
 */

/** Built-in command actions handled by the page. */
export type BuiltinAction = 'help' | 'new' | 'stats' | 'compact' | 'endpoint' | 'retry';

/** Built-in command names, with their aliases, mapped to an action or a dashboard route. */
export const BUILTIN_ACTIONS: Record<string, BuiltinAction> = {
  '?': 'help',
  help: 'help',
  menu: 'help',
  new: 'new',
  clear: 'new',
  context: 'stats',
  stats: 'stats',
  compact: 'compact',
  endpoint: 'endpoint',
  retry: 'retry',
};

/** Commands that open another page, as in the terminal and the 2.x dashboard. */
export const BUILTIN_VIEWS: Record<string, string> = {
  usage: '/usage',
  endpoints: '/endpoints',
  models: '/endpoints',
  model: '/endpoints',
  mcp: '/mcp-servers',
  mcps: '/mcp-servers',
  prompt: '/prompts',
  prompts: '/prompts',
  skill: '/skills',
  skills: '/skills',
  subagent: '/subagents',
  subagents: '/subagents',
  agents: '/subagents',
  pricing: '/pricing',
  plugin: '/hooks',
  plugins: '/hooks',
  hooks: '/hooks',
  commands: '/commands',
  keys: '/keybindings',
  keybindings: '/keybindings',
  shortcuts: '/keybindings',
  permissions: '/approval-rules',
  'approval-rules': '/approval-rules',
  sessions: '/sessions',
  settings: '/settings',
};

/** Where a completion came from; the list shows it next to the name. */
export type SlashSource = 'builtin' | 'skill' | 'command';

export interface SlashEntry {
  name: string;
  source: SlashSource;
  description?: string;
}

/** A typed slash command split into its name (lower case, without the slash) and argument text. */
export interface ParsedCommand {
  name: string;
  arg: string;
}

/** Parse `/name args`; null when the text is not a slash command. */
export function parseCommand(text: string): ParsedCommand | null {
  const raw = text.trim();
  if (!raw.startsWith('/') || raw.length < 2) return null;
  const split = raw.search(/\s/);
  const name = (split > 0 ? raw.slice(1, split) : raw.slice(1)).toLowerCase();
  const arg = split > 0 ? raw.slice(split + 1).trim() : '';
  return { name, arg };
}

const byName = (a: string, b: string) => (a.toLowerCase() < b.toLowerCase() ? -1 : a.toLowerCase() > b.toLowerCase() ? 1 : 0);

/**
 * Command completions for `text` with the caret at `caret`: only while the whole input is one `/word` and the caret
 * is at its end. Earlier entries win over later ones with the same name (built-ins first).
 */
export function matchCommands(text: string, caret: number, entries: SlashEntry[], limit = 12): SlashEntry[] {
  if (!text || text[0] !== '/' || caret !== text.length || /\s/.test(text) || limit < 1) return [];
  const prefix = text.slice(1).toLowerCase();
  const seen = new Set<string>();
  return entries
    .filter((entry) => {
      const key = entry.name.toLowerCase();
      if (!entry.name || !key.startsWith(prefix) || seen.has(key)) return false;
      seen.add(key);
      return true;
    })
    .sort((a, b) => byName(a.name, b.name))
    .slice(0, limit);
}

/** Argument completions for `/command <value>` (endpoint names for `/endpoint`). Returns the full replacement texts. */
export function matchArgument(text: string, caret: number, command: string, values: string[], limit = 12): string[] {
  if (!text || caret !== text.length || /[\r\n]/.test(text) || limit < 1) return [];
  const split = text.search(/[ \t]/);
  if (split < 0 || text.slice(0, split).toLowerCase() !== '/' + command.toLowerCase()) return [];
  const prefix = text.slice(split + 1).replace(/^\s+/, '').toLowerCase();
  if (prefix && /\s$/.test(prefix)) return [];
  const seen = new Set<string>();
  return values
    .filter((name) => {
      const key = name.toLowerCase();
      if (!name || !key.startsWith(prefix) || seen.has(key)) return false;
      seen.add(key);
      return true;
    })
    .sort(byName)
    .slice(0, limit)
    .map((name) => '/' + command + ' ' + name);
}

/** The `@mention` the caret is in: its start index and the text typed after `@`; null when not in one. */
export function mentionAt(text: string, caret: number): { start: number; prefix: string } | null {
  let start = caret - 1;
  while (start >= 0 && !/\s/.test(text[start])) start--;
  start++;
  if (text[start] !== '@') return null;
  if (start > 0 && !/\s/.test(text[start - 1])) return null;
  const prefix = text.slice(start + 1, caret);
  if (/["'`]/.test(prefix)) return null;
  return { start, prefix };
}

/** Replace the mention at `start` (up to the caret) with `@path` and a trailing space. */
export function insertMention(text: string, start: number, caret: number, path: string): { text: string; caret: number } {
  const quoted = /\s/.test(path) ? '"' + path + '"' : path;
  const before = text.slice(0, start) + '@' + quoted;
  const after = text.slice(caret);
  const spacer = path.endsWith('/') || after.startsWith(' ') ? '' : ' ';
  return { text: before + spacer + after, caret: before.length + spacer.length };
}

/** The built-in names offered in completion (one name per action or view; aliases still run). */
export function builtinEntries(): SlashEntry[] {
  return [...Object.keys(BUILTIN_ACTIONS), ...Object.keys(BUILTIN_VIEWS)].map((name) => ({ name, source: 'builtin' }));
}
