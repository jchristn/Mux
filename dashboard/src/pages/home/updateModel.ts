import type { UpdateCheckResult } from '../../api';

/** What the Home page's update notice shows: catalog keys with their values, and the page its button opens. */
export interface UpdateNotice {
  /** `available` shows the banner; `current` and `failed` only answer a Check for updates click. */
  kind: 'available' | 'current' | 'failed';
  /** The message's catalog key. */
  bodyKey: 'home.updateBody' | 'home.updateFailed' | 'home.updateCurrent';
  /** Values for the message's placeholders. */
  values: Record<string, string>;
  /** How to update: a catalog key with its values, or null. */
  howKey: 'home.updateRun' | 'home.updateCommand' | 'home.updateDownload' | null;
  howValues: Record<string, string>;
  /** The release page, or null when there is nothing to open. */
  url: string | null;
}

/** The release page used when the server knows no page for the release. */
export const LATEST_RELEASE_URL = 'https://github.com/jchristn/Mux/releases/latest';

/**
 * The notice for an update status. The dashboard only tells: one-line installs are told to run `mux update`,
 * package-manager installs get their command, and everything else a download link. Nothing here installs.
 */
export function updateNotice(status: UpdateCheckResult | null | undefined): UpdateNotice | null {
  if (!status) return null;
  if (status.updateAvailable && status.latestVersion) {
    const how: Pick<UpdateNotice, 'howKey' | 'howValues'> = status.canSelfUpdate
      ? { howKey: 'home.updateRun', howValues: {} }
      : status.updateCommand
        ? { howKey: 'home.updateCommand', howValues: { command: status.updateCommand } }
        : { howKey: 'home.updateDownload', howValues: {} };
    return {
      kind: 'available',
      bodyKey: 'home.updateBody',
      values: { latest: status.latestVersion, current: status.currentVersion },
      ...how,
      url: status.releaseUrl || LATEST_RELEASE_URL,
    };
  }
  if (status.error && !status.latestVersion) {
    return {
      kind: 'failed',
      bodyKey: 'home.updateFailed',
      values: { error: status.error },
      howKey: null,
      howValues: {},
      url: null,
    };
  }
  return {
    kind: 'current',
    bodyKey: 'home.updateCurrent',
    values: { current: status.currentVersion },
    howKey: null,
    howValues: {},
    url: null,
  };
}
