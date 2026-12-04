import { describe, expect, it, vi } from 'vitest';
import { takeBootstrapCode } from './bootstrapCode';

describe('takeBootstrapCode', () => {
  it('takes the code and strips it from the address bar, keeping other fragment parts', () => {
    const replaceState = vi.fn();
    const code = takeBootstrapCode({ hash: '#code=abc%20d&tab=2', pathname: '/dashboard', search: '?x=1' }, { replaceState });
    expect(code).toBe('abc d');
    expect(replaceState).toHaveBeenCalledWith(null, '', '/dashboard?x=1#tab=2');
  });

  it('returns null and leaves the address alone without a code', () => {
    const replaceState = vi.fn();
    expect(takeBootstrapCode({ hash: '', pathname: '/dashboard', search: '' }, { replaceState })).toBeNull();
    expect(replaceState).not.toHaveBeenCalled();
  });
});
