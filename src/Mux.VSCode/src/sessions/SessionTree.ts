import * as vscode from 'vscode';
import { ApiClient } from '../api/ApiClient';
import { readSettings, resolveDisplayLocale } from '../config/settings';
import { formatRelativeTime } from '../i18n/format';
import { MuxServerLifecycle } from '../server/lifecycle';
import { SessionSummary } from '../api/types';
import { logError } from '../util/logger';

/** A tree node wrapping a persisted session. */
export class SessionNode extends vscode.TreeItem {
    /**
     * Creates a node.
     *
     * @param session The session summary.
     * @param locale The display locale for the relative-time description.
     * @param nowMs The current epoch milliseconds, for the relative-time description.
     */
    public constructor(public readonly session: SessionSummary, locale: string, nowMs: number) {
        super(session.title || session.id, vscode.TreeItemCollapsibleState.None);
        this.id = session.id;
        const meta = SessionNode.metadataSummary(session);
        this.description = meta.length > 0
            ? `${session.model} · ${meta} · ${formatRelativeTime(locale, session.updatedUtc, nowMs)}`
            : `${session.model} · ${formatRelativeTime(locale, session.updatedUtc, nowMs)}`;
        this.tooltip = vscode.l10n.t('{0} — {1} messages', session.title || session.id, String(session.messageCount));
        this.contextValue = 'muxSession';
        this.iconPath = new vscode.ThemeIcon('comment-discussion');
        this.command = { command: 'mux.sessions.resume', title: vscode.l10n.t('Resume'), arguments: [this] };
    }

    /** A compact "#label key:value" summary of a session's metadata, or an empty string when it has none. */
    private static metadataSummary(session: SessionSummary): string {
        const parts: string[] = [];
        for (const label of session.labels ?? []) {
            parts.push(`#${label}`);
        }
        for (const tag of session.tags ?? []) {
            parts.push(`${tag.key}:${tag.value}`);
        }
        return parts.join(' ');
    }
}

/**
 * Lists the shared session store as an editor tree and hosts the management verbs. Because it reads the same
 * store the TUI and desktop write, a session created in any surface appears here on refresh, and every verb
 * here — resume, rename, duplicate, export, delete — is visible in the others.
 */
export class SessionTreeProvider implements vscode.TreeDataProvider<SessionNode> {
    private readonly changed = new vscode.EventEmitter<void>();
    public readonly onDidChangeTreeData = this.changed.event;

    private readonly lifecycle: MuxServerLifecycle;
    private readonly onResume: (id: string) => Promise<void>;

    /**
     * Creates the provider.
     *
     * @param lifecycle The server lifecycle used to obtain a client.
     * @param onResume Callback that loads a session into the chat panel.
     */
    public constructor(lifecycle: MuxServerLifecycle, onResume: (id: string) => Promise<void>) {
        this.lifecycle = lifecycle;
        this.onResume = onResume;
    }

    /** Re-reads the store and repaints the tree. */
    public refresh(): void {
        this.changed.fire();
    }

    public getTreeItem(element: SessionNode): vscode.TreeItem {
        return element;
    }

    public async getChildren(): Promise<SessionNode[]> {
        try {
            const client = await this.lifecycle.getClient(new vscode.CancellationTokenSource().token);
            const sessions = await client.getSessions();
            const locale = resolveDisplayLocale(readSettings());
            const now = Date.now();
            return sessions.map((session) => new SessionNode(session, locale, now));
        } catch (error) {
            logError('Failed to list sessions.', error);
            return [];
        }
    }

    /** Loads the selected session into the chat panel. */
    public async resume(node: SessionNode): Promise<void> {
        await this.onResume(node.session.id);
    }

    /** Renames a session, pinning the new title. */
    public async rename(node: SessionNode): Promise<void> {
        const title = await vscode.window.showInputBox({
            prompt: vscode.l10n.t('New title'),
            value: node.session.title,
        });
        if (title === undefined || title.trim().length === 0) {
            return;
        }

        await this.withClient(async (client) => {
            const detail = await client.getSessionDetail(node.session.id);
            await client.saveSession({
                id: node.session.id,
                title: title.trim(),
                endpointName: detail.endpointName,
                model: detail.model,
                messages: detail.messages,
            });
            this.refresh();
        });
    }

    /** Duplicates a session under a new id with a "(copy)" title. */
    public async duplicate(node: SessionNode): Promise<void> {
        await this.withClient(async (client) => {
            const detail = await client.getSessionDetail(node.session.id);
            await client.mux.sessions.createSession({
                title: `${detail.title} (copy)`,
                endpointName: detail.endpointName,
                model: detail.model,
                messages: detail.messages,
            });
            this.refresh();
        });
    }

    /** Edits a session's labels: prompts for a comma-separated set and reconciles it against the current one. */
    public async label(node: SessionNode): Promise<void> {
        const existing = (node.session.labels ?? []).join(', ');
        const entered = await vscode.window.showInputBox({
            prompt: vscode.l10n.t('Labels (comma-separated)'),
            value: existing,
        });
        if (entered === undefined) {
            return;
        }

        const desired = entered
            .split(',')
            .map((s) => s.trim())
            .filter((s) => s.length > 0);
        const desiredLower = new Set(desired.map((s) => s.toLowerCase()));
        const current = node.session.labels ?? [];
        const removeLabels = current.filter((l) => !desiredLower.has(l.toLowerCase()));

        await this.withClient(async (client) => {
            await client.patchSessionMetadata(node.session.id, { addLabels: desired, removeLabels: removeLabels });
            this.refresh();
        });
    }

    /** Edits a session's tags: prompts for a comma-separated key:value set and reconciles it. */
    public async tag(node: SessionNode): Promise<void> {
        const existing = (node.session.tags ?? []).map((t) => `${t.key}: ${t.value}`).join(', ');
        const entered = await vscode.window.showInputBox({
            prompt: vscode.l10n.t('Tags (key: value, comma-separated)'),
            value: existing,
        });
        if (entered === undefined) {
            return;
        }

        const setTags: Array<{ key: string; value: string }> = [];
        for (const part of entered.split(',')) {
            const colon = part.indexOf(':');
            if (colon < 0) {
                continue;
            }
            const key = part.slice(0, colon).trim();
            const value = part.slice(colon + 1).trim();
            if (key.length > 0 && value.length > 0) {
                setTags.push({ key, value });
            }
        }

        const keptKeys = new Set(setTags.map((t) => t.key.toLowerCase().replace(/\s+/g, '-')));
        const removeTagKeys = (node.session.tags ?? [])
            .map((t) => t.key)
            .filter((k) => !keptKeys.has(k.toLowerCase()));

        await this.withClient(async (client) => {
            await client.patchSessionMetadata(node.session.id, { setTags: setTags, removeTagKeys: removeTagKeys });
            this.refresh();
        });
    }

    /** Exports a session to a file the user chooses. */
    public async export(node: SessionNode): Promise<void> {
        const picked = await vscode.window.showQuickPick(
            [
                { label: vscode.l10n.t('Markdown'), format: 'md' as const },
                { label: vscode.l10n.t('HTML'), format: 'html' as const },
            ],
            { placeHolder: vscode.l10n.t('Export format') },
        );
        if (!picked) {
            return;
        }

        await this.withClient(async (client) => {
            const rendered = await client.getSessionExport(node.session.id, picked.format);
            const target = await vscode.window.showSaveDialog({ saveLabel: vscode.l10n.t('Export session'), defaultUri: vscode.Uri.file(rendered.filename) });
            if (!target) {
                return;
            }

            await vscode.workspace.fs.writeFile(target, Buffer.from(rendered.content, 'utf8'));
            void vscode.window.showInformationMessage(vscode.l10n.t('Session exported.'));
        });
    }

    /** Deletes a session after a modal confirmation. */
    public async delete(node: SessionNode): Promise<void> {
        const confirm = await vscode.window.showWarningMessage(
            vscode.l10n.t('Delete "{0}"? This cannot be undone.', node.session.title || node.session.id),
            { modal: true },
            vscode.l10n.t('Delete'),
        );
        if (!confirm) {
            return;
        }

        await this.withClient(async (client) => {
            await client.deleteSession(node.session.id);
            this.refresh();
        });
    }

    private async withClient(action: (client: ApiClient) => Promise<void>): Promise<void> {
        try {
            const client = await this.lifecycle.getClient(new vscode.CancellationTokenSource().token);
            await action(client);
        } catch (error) {
            logError('A session operation failed.', error);
            void vscode.window.showErrorMessage(error instanceof Error ? error.message : String(error));
        }
    }
}
