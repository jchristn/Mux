import { describe, expect, it } from 'vitest';
import { normalizeCategory, skillTemplate, validateSkill } from './skillModel';

describe('skillModel', () => {
  it('normalizes categories to kebab case', () => {
    expect(normalizeCategory('  Cloud Ops ')).toBe('cloud-ops');
    expect(normalizeCategory('--A__b--')).toBe('a-b');
    expect(normalizeCategory('   ')).toBe('');
  });

  it('validates the id and body', () => {
    expect(validateSkill('', 'x')).toEqual({ field: 'id', key: 'errors.detail.Required' });
    expect(validateSkill('-bad', 'x')).toEqual({ field: 'id', key: 'skills.idInvalid' });
    expect(validateSkill('my skill', 'x')).toEqual({ field: 'id', key: 'skills.idInvalid' });
    expect(validateSkill('good-1', '  ')).toEqual({ field: 'body', key: 'errors.detail.Required' });
    expect(validateSkill('good-1', 'body')).toBeNull();
  });

  it('starts new skills from a template naming the id', () => {
    expect(skillTemplate('deploy')).toContain('name: deploy');
    expect(skillTemplate('')).toContain('name: my-skill');
  });
});
