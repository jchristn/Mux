import { describe, expect, it } from 'vitest';
import { API_KEY_PLACEHOLDER, snippetBase, snippetHeaders } from './explorerModel';

describe('explorer snippets', () => {
  it('writes the loopback name as 127.0.0.1 on a direct page and keeps the port', () => {
    expect(snippetBase('http://localhost:8710', false, null, false)).toBe('http://127.0.0.1:8710'); // check-source: allow-localhost (input to the rewrite)
    expect(snippetBase('http://127.0.0.1:23991', false, null, false)).toBe('http://127.0.0.1:23991');
    expect(snippetBase('https://box.example:9000', false, null, false)).toBe('https://box.example:9000');
  });

  it('points a relayed page at the machine listener', () => {
    expect(snippetBase('https://app.usemux.ai', true, 23991, false)).toBe('http://127.0.0.1:23991');
    expect(snippetBase('https://app.usemux.ai', true, null, true)).toBe('https://127.0.0.1:8710');
  });

  it('sends the bearer placeholder, JSON content type for bodies, and user headers last', () => {
    expect(snippetHeaders({ 'X-Test': '1' }, true)).toEqual({
      Authorization: 'Bearer ' + API_KEY_PLACEHOLDER,
      'Content-Type': 'application/json',
      'X-Test': '1',
    });
    expect(snippetHeaders({}, false)).toEqual({ Authorization: 'Bearer ' + API_KEY_PLACEHOLDER });
    expect(snippetHeaders({ Authorization: 'Bearer other' }, false).Authorization).toBe('Bearer other');
  });
});
