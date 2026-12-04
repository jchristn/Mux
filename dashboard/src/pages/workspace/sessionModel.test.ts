import { describe, expect, it } from 'vitest';
import { formatTags, metadataPatch, parseLabels, parseTags, renameBody } from './sessionModel';

describe('sessionModel', () => {
  it('parses labels, trimming and dropping duplicates', () => {
    expect(parseLabels(' bug, Bug ,, feature ')).toEqual(['bug', 'feature']);
    expect(parseLabels('')).toEqual([]);
  });

  it('parses tags with either separator and reports bad lines', () => {
    const parsed = parseTags('ticket: MUX-1\nowner=joel\n\nnovalue:\njunk\nticket: MUX-2');
    expect(parsed.tags).toEqual([
      { key: 'ticket', value: 'MUX-2' },
      { key: 'owner', value: 'joel' },
    ]);
    expect(parsed.invalid).toEqual(['novalue:', 'junk']);
    expect(formatTags(parsed.tags)).toBe('ticket: MUX-2\nowner: joel');
  });

  it('builds the minimal metadata patch', () => {
    const current = { labels: ['bug', 'old'], tags: [{ key: 'ticket', value: 'A' }, { key: 'gone', value: 'x' }] };
    expect(metadataPatch(current, ['BUG', 'new'], [{ key: 'ticket', value: 'B' }])).toEqual({
      addLabels: ['new'],
      removeLabels: ['old'],
      setTags: [{ key: 'ticket', value: 'B' }],
      removeTagKeys: ['gone'],
    });
    expect(metadataPatch(current, ['bug', 'old'], current.tags)).toBeNull();
  });

  it('renames by replacing the whole session', () => {
    const body = renameBody(
      { id: 'ses_1', title: 'a', endpointName: 'ep', model: 'm', workingDirectory: '', messages: [{ role: 'user', content: 'hi', displayOnly: false }], labels: ['x'], tags: [] },
      '  New title ',
    );
    expect(body).toEqual({
      title: 'New title',
      endpointName: 'ep',
      model: 'm',
      labels: ['x'],
      tags: [],
      messages: [{ role: 'user', content: 'hi', displayOnly: false }],
    });
  });
});
