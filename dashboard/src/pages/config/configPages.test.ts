import { describe, expect, it } from 'vitest';
import { chordFromKey } from './KeybindingsPage';
import { missingPlaceholders } from './PromptCatalogTab';

describe('chord capture', () => {
  it('maps browser keys to the terminal vocabulary', () => {
    expect(chordFromKey({ key: 'K', ctrlKey: true, altKey: false, shiftKey: true })).toEqual({ ctrl: true, alt: false, shift: true, key: 'k' });
    expect(chordFromKey({ key: 'ArrowUp', ctrlKey: false, altKey: true, shiftKey: false })?.key).toBe('up');
    expect(chordFromKey({ key: 'F5', ctrlKey: false, altKey: false, shiftKey: false })?.key).toBe('f5');
  });
  it('ignores lone modifiers and unbindable keys', () => {
    expect(chordFromKey({ key: 'Control', ctrlKey: true, altKey: false, shiftKey: false })).toBeNull();
    expect(chordFromKey({ key: '~', ctrlKey: false, altKey: false, shiftKey: true })).toBeNull();
  });
});

describe('prompt placeholders', () => {
  const entry = {
    key: 'title.user',
    kind: 'title-generation',
    scope: 'Global',
    displayName: 'Title',
    description: '',
    placeholders: ['{Conversation}', '{Unused}'],
    default: 'Summarize {Conversation}',
    effective: 'Summarize {Conversation}',
    overridden: false,
    editable: true,
  };
  it('reports placeholders the default uses that the draft dropped', () => {
    expect(missingPlaceholders(entry, 'Summarize it')).toEqual(['{Conversation}']);
    expect(missingPlaceholders(entry, 'Title for {Conversation}')).toEqual([]);
  });
});
