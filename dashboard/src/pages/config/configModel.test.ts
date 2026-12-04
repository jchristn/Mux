import { describe, expect, it } from 'vitest';
import {
  blankMcp,
  buildChord,
  commandBody,
  commandToForm,
  copyName,
  hookBody,
  hookToForm,
  invalidEnvLine,
  joinArgs,
  mcpBody,
  mcpTarget,
  mcpToForm,
  parseChord,
  parseEnvLines,
  splitArgs,
  subagentBody,
  subagentToForm,
  validateCommand,
  validateHook,
  validateMcp,
  validateSubagent,
} from './configModel';

describe('arguments', () => {
  it('splits on whitespace and honors quotes and escapes', () => {
    expect(splitArgs('  -y  @scope/server "a b" \'c d\' e\\ f ""')).toEqual(['-y', '@scope/server', 'a b', 'c d', 'e f', '']);
  });
  it('round-trips through join', () => {
    const args = ['--root', 'C:\\My Files', 'say "hi"', '', 'plain'];
    expect(splitArgs(joinArgs(args))).toEqual(args);
  });
});

describe('environment lines', () => {
  it('trims and drops blank lines', () => {
    expect(parseEnvLines(' A=1 \n\nB=${HOME}\n')).toEqual(['A=1', 'B=${HOME}']);
  });
  it('flags a line without KEY=', () => {
    expect(invalidEnvLine(['A=1', 'oops'])).toBe('oops');
    expect(invalidEnvLine(['A=', 'B.C=x'])).toBeNull();
  });
});

describe('chords', () => {
  it('parses and rebuilds in canonical order', () => {
    expect(parseChord('Shift+Control+K')).toEqual({ ctrl: true, alt: false, shift: true, key: 'k' });
    expect(buildChord(parseChord('shift+alt+ctrl+f5'))).toBe('ctrl+alt+shift+f5');
  });
  it('is empty without a key', () => {
    expect(buildChord({ ctrl: true, alt: false, shift: false, key: '' })).toBe('');
    expect(parseChord(null)).toEqual({ ctrl: false, alt: false, shift: false, key: '' });
  });
});

describe('MCP servers', () => {
  it('requires a command for stdio and a URL for http', () => {
    expect(validateMcp(blankMcp())).toEqual({ name: 'errors.detail.Required', command: 'errors.detail.Required' });
    const http = { ...blankMcp(), name: 'x', transport: 'http', url: 'ftp://x', authType: 'apikey' };
    expect(validateMcp(http)).toEqual({ url: 'mcp.urlInvalid', authHeader: 'errors.detail.Required' });
  });
  it('builds a stdio body without http fields', () => {
    const body = mcpBody({ ...blankMcp(), name: ' fs ', command: 'npx', args: '-y server', env: 'A=1', authSecret: 'ignored' });
    expect(body).toEqual({
      name: 'fs',
      transport: 'stdio',
      command: 'npx',
      args: ['-y', 'server'],
      env: ['A=1'],
      url: null,
      mcpPath: null,
      authType: 'none',
      authHeader: null,
    });
  });
  it('sends the secret only when typed', () => {
    const form = { ...blankMcp(), name: 'h', transport: 'http', url: 'http://127.0.0.1:9', authType: 'bearer' };
    expect('authSecret' in mcpBody(form)).toBe(false);
    expect(mcpBody({ ...form, authSecret: 's' }).authSecret).toBe('s');
  });
  it('shows the target', () => {
    const dto = { name: 'h', transport: 'http', url: 'http://127.0.0.1:9', mcpPath: '/mcp', args: [], env: [], authType: 'none', authSecretSet: false };
    expect(mcpTarget(dto)).toBe('http://127.0.0.1:9/mcp');
    expect(mcpTarget({ ...dto, url: 'http://127.0.0.1:9/' })).toBe('http://127.0.0.1:9/mcp');
    expect(mcpToForm({ ...dto, transport: 'stdio', command: 'node', args: ['a b'] }).args).toBe('"a b"');
  });
});

describe('subagents', () => {
  it('validates name, prompt, and iterations', () => {
    expect(validateSubagent({ ...subagentToForm(null), name: 'bad name', maxIterations: 0 })).toEqual({
      name: 'subagents.nameInvalid',
      systemPrompt: 'errors.detail.Required',
      maxIterations: 'subagents.iterationsInvalid',
    });
  });
  it('turns blanks into inherit (null)', () => {
    const body = subagentBody({ ...subagentToForm(null), name: 'a', systemPrompt: 'p' });
    expect(body.endpointName).toBeNull();
    expect(body.isolation).toBeNull();
    expect(body.maxIterations).toBeNull();
  });
});

describe('hooks and commands', () => {
  it('keeps the matcher only for tool events', () => {
    const form = { ...hookToForm(null), command: 'x', matcher: 'grep|glob' };
    expect(hookBody(form).matcher).toBe('');
    expect(hookBody({ ...form, event: 'pre-tool-use' }).matcher).toBe('grep|glob');
  });
  it('validates command and timeout', () => {
    expect(validateHook({ ...hookToForm(null), timeoutMs: null })).toEqual({
      command: 'errors.detail.Required',
      timeoutMs: 'hooks.timeoutInvalid',
    });
  });
  it('strips a leading slash from command names', () => {
    const form = { ...commandToForm(null), name: '/deploy', command: 'make' };
    expect(validateCommand(form)).toEqual({});
    expect(commandBody(form).name).toBe('deploy');
    expect(validateCommand({ ...form, name: 'two words' }).name).toBe('commands.nameInvalid');
  });
  it('names copies uniquely', () => {
    expect(copyName('a', [])).toBe('a-copy');
    expect(copyName('a', ['a-copy', 'a-copy-2'])).toBe('a-copy-3');
  });
});
