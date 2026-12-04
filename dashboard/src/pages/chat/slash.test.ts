import { describe, expect, it } from 'vitest';
import { builtinEntries, insertMention, matchArgument, matchCommands, mentionAt, parseCommand, type SlashEntry } from './slash';

const entries: SlashEntry[] = [
  ...builtinEntries(),
  { name: 'code-review', source: 'skill', description: 'Review a branch' },
  { name: 'Clear', source: 'skill' },
  { name: 'deploy', source: 'command' },
];

describe('matchCommands', () => {
  it('matches by prefix, sorted, built-ins winning over a skill with the same name', () => {
    const names = matchCommands('/c', 2, entries).map((e) => e.name);
    expect(names).toEqual(['clear', 'code-review', 'commands', 'compact', 'context']);
    expect(matchCommands('/cl', 3, entries)[0].source).toBe('builtin');
  });

  it('offers nothing once there is a space, the caret is not at the end, or the text is not a command', () => {
    expect(matchCommands('/code ', 6, entries)).toEqual([]);
    expect(matchCommands('/co', 1, entries)).toEqual([]);
    expect(matchCommands('hello', 5, entries)).toEqual([]);
  });

  it('respects the limit', () => {
    expect(matchCommands('/', 1, entries, 3)).toHaveLength(3);
  });
});

describe('matchArgument', () => {
  it('completes endpoint names after /endpoint', () => {
    expect(matchArgument('/endpoint ol', 12, 'endpoint', ['ollama', 'openai', 'Ollama'])).toEqual(['/endpoint ollama']);
    expect(matchArgument('/endpoint ', 10, 'endpoint', ['b', 'a'])).toEqual(['/endpoint a', '/endpoint b']);
    expect(matchArgument('/skills x', 9, 'endpoint', ['x'])).toEqual([]);
  });
});

describe('parseCommand', () => {
  it('splits the name and arguments', () => {
    expect(parseCommand(' /Code-Review  main branch ')).toEqual({ name: 'code-review', arg: 'main branch' });
    expect(parseCommand('/new')).toEqual({ name: 'new', arg: '' });
    expect(parseCommand('hello')).toBeNull();
    expect(parseCommand('/')).toBeNull();
  });
});

describe('mentions', () => {
  it('finds the mention the caret is in', () => {
    expect(mentionAt('read @src/ma', 12)).toEqual({ start: 5, prefix: 'src/ma' });
    expect(mentionAt('@', 1)).toEqual({ start: 0, prefix: '' });
    expect(mentionAt('mail me@example', 15)).toBeNull();
    expect(mentionAt('no mention', 10)).toBeNull();
  });

  it('inserts a path, quoting one with spaces', () => {
    expect(insertMention('read @src/ma now', 5, 12, 'src/main.ts')).toEqual({ text: 'read @src/main.ts now', caret: 17 });
    expect(insertMention('@do', 0, 3, 'docs/')).toEqual({ text: '@docs/', caret: 6 });
    expect(insertMention('@my', 0, 3, 'my file.txt').text).toBe('@"my file.txt" ');
  });
});
