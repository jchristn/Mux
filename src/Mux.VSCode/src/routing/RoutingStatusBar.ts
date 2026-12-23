import * as vscode from 'vscode';
import type { RoutingSettingsDto } from '@mux/sdk/rest';
import { MuxServerLifecycle } from '../server/lifecycle';
import { routingChoices, routingStatusView } from './routingModel';

/**
 * A status-bar item showing the active model routing profile (routing.json) and today's spend, with the spend caps in
 * its tooltip. It polls the local hub every thirty seconds while connected, hides when there are no profiles and no
 * caps, turns to the warning color once today's spend reaches the daily cap, and on click picks the active profile
 * (or Off) with `GET`/`PUT /v3.0/api/settings/routing`, the same file the terminal, desktop, and dashboard edit.
 */
export class RoutingStatusBar implements vscode.Disposable {
    private readonly item: vscode.StatusBarItem;
    private readonly timer: ReturnType<typeof setInterval>;
    private readonly subscription: vscode.Disposable;

    /**
     * Creates the item and starts polling.
     *
     * @param lifecycle The server lifecycle used to reach the local hub.
     */
    public constructor(private readonly lifecycle: MuxServerLifecycle) {
        this.item = vscode.window.createStatusBarItem(vscode.StatusBarAlignment.Left, 97);
        this.item.command = 'mux.routing';
        this.timer = setInterval(() => void this.refresh(), 30000);
        this.subscription = lifecycle.onDidChangeState((state) => {
            if (state.connected) {
                void this.refresh();
            } else {
                this.item.hide();
            }
        });
        void this.refresh();
    }

    /** Reads the routing settings now and redraws. */
    public async refresh(): Promise<void> {
        if (!this.lifecycle.state.connected) {
            return;
        }

        try {
            this.render(await this.load());
        } catch {
            // The hub may predate routing or be restarting; keep the last state.
        }
    }

    /** Picks the active profile, or Off, and saves it. */
    public async pick(): Promise<void> {
        let dto: RoutingSettingsDto;
        try {
            dto = await this.load();
        } catch (err) {
            void vscode.window.showErrorMessage(vscode.l10n.t('Could not read routing: {0}', err instanceof Error ? err.message : String(err)));
            return;
        }

        if ((dto.profiles ?? []).length === 0) {
            void vscode.window.showInformationMessage(vscode.l10n.t('No routing profiles yet. Add them in the web dashboard, the desktop app, or routing.json.'));
            return;
        }

        const items = routingChoices(dto).map((choice) => ({
            label: (choice.active ? '$(check) ' : '') + (choice.value === null ? vscode.l10n.t('Off') : choice.label),
            description: choice.value === null ? vscode.l10n.t('Every call uses the run\'s own endpoint') : choice.detail,
            value: choice.value,
        }));
        const picked = await vscode.window.showQuickPick(items, { placeHolder: vscode.l10n.t('Choose the routing profile for new runs') });
        if (!picked) {
            return;
        }

        try {
            const client = await this.lifecycle.getClient(new vscode.CancellationTokenSource().token);
            const saved = await client.mux.settings.putRoutingSettings({ activeProfile: picked.value, profiles: dto.profiles });
            this.render(saved);
            void vscode.window.showInformationMessage(
                picked.value === null ? vscode.l10n.t('Routing is off.') : vscode.l10n.t('Routing profile {0} is active for new runs.', picked.value),
            );
        } catch (err) {
            void vscode.window.showErrorMessage(vscode.l10n.t('Could not change routing: {0}', err instanceof Error ? err.message : String(err)));
        }
    }

    private async load(): Promise<RoutingSettingsDto> {
        const client = await this.lifecycle.getClient(new vscode.CancellationTokenSource().token);
        return client.mux.settings.getRoutingSettings();
    }

    private render(dto: RoutingSettingsDto): void {
        const view = routingStatusView(dto);
        if (view.hidden) {
            this.item.hide();
            return;
        }

        const none = vscode.l10n.t('none');
        this.item.text = `$(git-compare) ${view.profile ?? vscode.l10n.t('Off')} · ${vscode.l10n.t('{0} today', view.today)}`;
        this.item.tooltip = new vscode.MarkdownString(
            [
                `**${vscode.l10n.t('Model routing: {0}', view.profile ?? vscode.l10n.t('Off'))}**`,
                '',
                vscode.l10n.t('Spent today: {0}. Spend caps: {1} per run, {2} per day.', view.today, view.runCap ?? none, view.dayCap ?? none),
                ...(view.capReached ? ['', vscode.l10n.t('The daily spend cap is reached: new runs stop before their first model call.')] : []),
            ].join('\n'),
        );
        this.item.backgroundColor = view.capReached ? new vscode.ThemeColor('statusBarItem.warningBackground') : undefined;
        this.item.show();
    }

    public dispose(): void {
        clearInterval(this.timer);
        this.subscription.dispose();
        this.item.dispose();
    }
}
