import { describe, expect, it } from 'vitest';
import { en, flattenKeys, isRtl, normalizeLocale, resources, LOCALES } from './index';

const PLURAL = /_(zero|one|two|few|many|other)$/;

describe('catalog', () => {
  it('normalizes locale tags', () => {
    expect(normalizeLocale('de-AT')).toBe('de');
    expect(normalizeLocale('pt-BR')).toBe('pt');
    expect(normalizeLocale('zh-Hans-CN')).toBe('zh');
    expect(normalizeLocale('kanji')).toBe('ja');
    expect(normalizeLocale('xx')).toBe('en');
    expect(normalizeLocale(null)).toBe('en');
    expect(isRtl('ar')).toBe(true);
  });
  it('has a resource for every registered locale with the same keys as English', () => {
    // Plural keys compare by base name: each locale carries its own CLDR categories (ja `_other`, ar all six).
    const base = (keys: string[]) => [...new Set(keys.map((k) => k.replace(PLURAL, '')))].sort();
    const keys = base(flattenKeys(en));
    for (const locale of LOCALES) {
      const catalog = resources[locale.code];
      expect(catalog, locale.code).toBeDefined();
      const own = flattenKeys(catalog.translation);
      expect(base(own), locale.code).toEqual(keys);
      const categories = new Intl.PluralRules(locale.code.startsWith('qps') ? 'en' : locale.code).resolvedOptions()
        .pluralCategories;
      for (const key of own.filter((k) => PLURAL.test(k)))
        expect(categories, locale.code + ' ' + key).toContain(key.slice(key.lastIndexOf('_') + 1));
    }
  });
  it('pseudo-locales keep interpolation tokens', () => {
    const value = resources["qps-ploc"].translation.endpoints.editTitle;
    expect(value).toContain('{{name}}');
    expect(value.length).toBeGreaterThan(en.endpoints.editTitle.length);
  });
});
