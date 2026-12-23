/**
 * The chat webview's HTML: the page shell, the inlined assets, and the localized UI strings it reads from
 * `window.MUX_STRINGS`. Split from ChatViewProvider.ts to keep that file within the size budget.
 */

import * as crypto from 'crypto';
import * as fs from 'fs';
import * as vscode from 'vscode';
import { PALETTE_UPDATE_SCRIPT, paletteStyleTag } from '../theme/palette';
import { PaletteService } from '../theme/PaletteService';
import { logError } from '../util/logger';

/** The slash commands the chat composer completes. */
export const CHAT_SLASH_COMMANDS = ["?", "help", "clear", "new", "endpoints", "endpoint", "models", "model", "usage", "settings", "about", "reconnect", "cwd", "retry"];

/** The full HTML for the chat webview, with a fresh CSP nonce. */
export function renderChatHtml(webview: vscode.Webview, extensionUri: vscode.Uri): string {
    const nonce = crypto.randomBytes(16).toString('hex');
    const asset = (...parts: string[]): vscode.Uri =>
        webview.asWebviewUri(vscode.Uri.joinPath(extensionUri, 'dashboard', 'chat', ...parts));
    const strings = JSON.stringify(uiStrings());
    const csp = [
        "default-src 'none'",
        `style-src ${webview.cspSource} 'nonce-${nonce}'`,
        `script-src 'nonce-${nonce}'`,
        `font-src ${webview.cspSource}`,
    ].join('; ');

    return `<!DOCTYPE html>
<html lang="${vscode.env.language}">
<head>
<meta charset="UTF-8" />
<meta http-equiv="Content-Security-Policy" content="${csp}" />
<link rel="stylesheet" href="${asset('style.css')}" />
${paletteStyleTag(nonce, PaletteService.css)}
</head>
<body>
<div id="transcript" aria-live="polite"></div>
<div id="notice" role="status"></div>
<form id="composer">
  <div id="slash-completions" class="slash-completion" hidden></div>
  <textarea id="input" rows="1" placeholder="${uiStrings()['composer.aria']}" aria-label="${uiStrings()['composer.aria']}"></textarea>
  <button id="send-now" type="button" hidden title="${uiStrings()['composer.sendNowTip']}">${uiStrings()['composer.sendNow']}</button>
  <button id="send" type="submit">${uiStrings()['composer.send']}</button>
</form>
<script nonce="${nonce}">${PALETTE_UPDATE_SCRIPT}</script>
<script nonce="${nonce}">window.MUX_STRINGS = ${strings}; window.MUX_SLASH_COMMANDS = ${JSON.stringify(CHAT_SLASH_COMMANDS)};</script>
<script nonce="${nonce}">${readAsset(extensionUri, 'markdown.js')}</script>
<script nonce="${nonce}">${readAsset(extensionUri, 'slash-completion.js')}</script>
<script nonce="${nonce}" src="${asset('main.js')}"></script>
</body>
</html>`;
}

// Reads a dashboard asset from disk to inline into the page. The Markdown renderer is inlined (rather than
// loaded as a separate <script src>) so it is guaranteed to be defined before main.js runs; a separate
// resource load can silently fail and leave replies rendering as plain text.
function readAsset(extensionUri: vscode.Uri, name: string): string {
    try {
        return fs.readFileSync(vscode.Uri.joinPath(extensionUri, 'dashboard', 'chat', name).fsPath, 'utf8');
    } catch (error) {
        logError(`Failed to read webview asset ${name}.`, error);
        return '';
    }
}

function uiStrings(): Record<string, string> {
    return {
        'composer.send': vscode.l10n.t('Send'),
        'composer.stop': vscode.l10n.t('Stop'),
        'composer.sendNow': vscode.l10n.t('Send now'),
        'composer.sendNowTip': vscode.l10n.t('Send the text into the running turn; the model sees it before its next step (Ctrl+Enter).'),
        'steering.label': vscode.l10n.t('Sent during the turn'),
        'composer.aria': vscode.l10n.t('Message mux'),
        'empty.title': vscode.l10n.t('Ask mux about your code'),
        'empty.hint': vscode.l10n.t('Attach the file, selection, diagnostics, or diff and ask a question.'),
        'approval.title': vscode.l10n.t('Allow mux to run {0}?'),
        'approval.approve': vscode.l10n.t('Approve'),
        'approval.always': vscode.l10n.t('Approve for session'),
        'approval.deny': vscode.l10n.t('Deny'),
        'approval.alwaysAllow': vscode.l10n.t('Always allow {0}'),
        'approval.askedBy': vscode.l10n.t('Asked by approval rule {0}'),
        'thinking.label': vscode.l10n.t('Thinking'),
        'stopped': vscode.l10n.t('(stopped)'),
        'role.you': vscode.l10n.t('You'),
        'role.mux': vscode.l10n.t('mux'),
        'role.error': vscode.l10n.t('Error'),
        'stats.tokens': vscode.l10n.t('tokens'),
        'stats.ttft': vscode.l10n.t('Time to first token'),
        'stats.streaming': vscode.l10n.t('Streaming'),
        'stats.total': vscode.l10n.t('Total time'),
        'stats.input': vscode.l10n.t('Input tokens'),
        'stats.output': vscode.l10n.t('Output tokens'),
        'stats.totalTokens': vscode.l10n.t('Total tokens'),
        'retry.label': vscode.l10n.t('Retry'),
        'retry.title': vscode.l10n.t('Retry this turn: restore its files and the conversation to before it, then run it again'),
    };
}
