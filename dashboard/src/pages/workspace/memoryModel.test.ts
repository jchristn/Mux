import { describe, expect, it } from 'vitest';
import { createBody, memoryForm, updateBody, validateMemory } from './memoryModel';

const saved = {
  id: 'style',
  name: 'style',
  scope: 'global' as const,
  description: 'Code style',
  content: 'Use tabs.',
  createdUtc: '',
  updatedUtc: '',
};

describe('memoryModel', () => {
  it('starts blank, edits in place, and copies with a new name', () => {
    expect(memoryForm(null, false)).toEqual({ name: '', scope: 'project', description: '', content: '' });
    expect(memoryForm(saved, false).name).toBe('style');
    expect(memoryForm(saved, true)).toEqual({ name: 'style-copy', scope: 'global', description: 'Code style', content: 'Use tabs.' });
  });

  it('needs a name and some text', () => {
    expect(validateMemory({ name: ' ', scope: 'project', description: '', content: 'x' })?.field).toBe('name');
    expect(validateMemory({ name: 'a', scope: 'project', description: '', content: ' ' })).toEqual({
      field: 'content',
      key: 'memory.contentRequired',
    });
    expect(validateMemory({ name: 'a', scope: 'project', description: 'd', content: '' })).toBeNull();
  });

  it('builds create and update bodies', () => {
    expect(createBody({ name: ' a ', scope: 'global', description: ' ', content: 'text' })).toEqual({
      name: 'a',
      scope: 'global',
      description: null,
      content: 'text',
    });
    expect(updateBody({ name: 'a', scope: 'global', description: 'd ', content: 'c' })).toEqual({ description: 'd', content: 'c' });
  });
});
