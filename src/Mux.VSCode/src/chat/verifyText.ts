/**
 * The localized chat notice for a verify event. Kept apart from chatEvents.ts, which has no `vscode` reference.
 */

import * as vscode from 'vscode';
import { VerifyNotice } from './chatEvents';

/** The notice line for a verify event, in the user's language. */
export function verifyText(notice: VerifyNotice): string {
    switch (notice.kind) {
        case 'started':
            return vscode.l10n.t('Verify: running {0} (attempt {1})', notice.command, notice.attempt);
        case 'passed':
            return vscode.l10n.t('Verify passed: {0} ({1} ms)', notice.command, notice.durationMs);
        case 'handed_back':
            return vscode.l10n.t('Verify failed (exit code {0}); the output went back to the model to fix.', notice.exitCode);
        case 'limit_reached':
            return vscode.l10n.t('Verify failed (exit code {0}); the attempt limit for this run is used up.', notice.exitCode);
        default:
            return vscode.l10n.t('Verify failed (exit code {0}); hand-back is off, so the model was not asked to fix it.', notice.exitCode);
    }
}
