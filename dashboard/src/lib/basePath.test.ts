import { describe, expect, it } from 'vitest';
import { relayBase, routerBase } from './basePath';

function page(content: string | null): Document {
  const doc = document.implementation.createHTMLDocument('t');
  if (content !== null) {
    const meta = doc.createElement('meta');
    meta.setAttribute('name', 'mux-base-path');
    meta.setAttribute('content', content);
    doc.head.appendChild(meta);
  }
  return doc;
}

describe('basePath', () => {
  it('reads the relay prefix and rejects unsafe values', () => {
    expect(relayBase(page('/m/mch_abc'))).toBe('/m/mch_abc');
    expect(relayBase(page(''))).toBe('');
    expect(relayBase(page(null))).toBe('');
    expect(relayBase(page('javascript:alert(1)'))).toBe('');
    expect(relayBase(page('/m/<x>'))).toBe('');
  });

  it('runs the router under /dashboard only when the page is served there', () => {
    expect(routerBase('/dashboard/endpoints', page(''))).toBe('/dashboard');
    expect(routerBase('/dashboard', page(''))).toBe('/dashboard');
    expect(routerBase('/m/mch_abc/dashboard/usage', page('/m/mch_abc'))).toBe('/m/mch_abc/dashboard');
    expect(routerBase('/endpoints', page(''))).toBe('');
  });
});
