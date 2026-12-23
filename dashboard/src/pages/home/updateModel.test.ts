import { describe, expect, it } from 'vitest';
import type { UpdateCheckResult } from '../../api';
import { en } from '../../i18n/catalog/en';
import { LATEST_RELEASE_URL, updateNotice } from './updateModel';

const base: UpdateCheckResult = {
  currentVersion: '3.1.0',
  latestVersion: '3.1.1',
  updateAvailable: true,
  checkedUtc: '2026-12-22T09:00:00Z',
  releaseUrl: 'https://github.com/jchristn/Mux/releases/tag/v3.1.1',
  error: null,
  installMethod: 'install-script',
  canSelfUpdate: true,
  updateCommand: 'mux update',
};

describe('updateNotice', () => {
  it('tells a one-line install to run mux update and links the release', () => {
    const n = updateNotice(base)!;
    expect(n.kind).toBe('available');
    expect(n.bodyKey).toBe('home.updateBody');
    expect(n.values).toEqual({ latest: '3.1.1', current: '3.1.0' });
    expect(n.howKey).toBe('home.updateRun');
    expect(n.url).toBe(base.releaseUrl);
  });

  it('gives a package-manager install its command, and anything else a download', () => {
    const brew = updateNotice({
      ...base,
      installMethod: 'homebrew',
      canSelfUpdate: false,
      updateCommand: 'brew upgrade mux',
    })!;
    expect(brew.howKey).toBe('home.updateCommand');
    expect(brew.howValues).toEqual({ command: 'brew upgrade mux' });
    const app = updateNotice({
      ...base,
      installMethod: 'mac-app',
      canSelfUpdate: false,
      updateCommand: null,
      releaseUrl: null,
    })!;
    expect(app.howKey).toBe('home.updateDownload');
    expect(app.url).toBe(LATEST_RELEASE_URL);
  });

  it('reports current, failed, and nothing', () => {
    expect(updateNotice({ ...base, updateAvailable: false, latestVersion: '3.1.0' })!.kind).toBe('current');
    const failed = updateNotice({ ...base, updateAvailable: false, latestVersion: null, error: 'offline' })!;
    expect(failed.kind).toBe('failed');
    expect(failed.values).toEqual({ error: 'offline' });
    expect(failed.url).toBeNull();
    expect(updateNotice({ ...base, updateAvailable: true, latestVersion: null })!.kind).toBe('current');
    expect(updateNotice(null)).toBeNull();
    expect(updateNotice(undefined)).toBeNull();
  });

  it('a failed refresh after a good answer still shows the update', () => {
    expect(updateNotice({ ...base, error: 'timed out' })!.kind).toBe('available');
  });

  it('has every key it uses in the English catalog', () => {
    const home = en.home as Record<string, string>;
    for (const key of [
      'updateTitle',
      'updateBody',
      'updateRun',
      'updateCommand',
      'updateDownload',
      'updateOpenRelease',
      'updateCheck',
      'updateChecking',
      'updateCurrent',
      'updateFailed',
    ]) {
      expect(home[key]).toBeTruthy();
    }
    expect(home.updateBody).toContain('{{latest}}');
    expect(home.updateCommand).toContain('{{command}}');
  });
});
