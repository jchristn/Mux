import * as vscode from 'vscode';
import { MuxServerLifecycle } from '../server/lifecycle';
import { pricingSummary, refreshMessage } from './pricingText';

/**
 * `mux: Refresh pricing`: fetches the configured pricing source's prices now and reports the outcome.
 *
 * @param lifecycle The server lifecycle used to reach the local server.
 */
export async function runRefreshPricing(lifecycle: MuxServerLifecycle): Promise<void> {
    const client = await connect(lifecycle);
    if (!client) {
        return;
    }

    const result = await vscode.window.withProgress(
        { location: vscode.ProgressLocation.Notification, title: vscode.l10n.t('Refreshing prices…') },
        () => client.mux.usage.refreshPricing(),
    );
    const message = refreshMessage(result);
    if (message.failed) {
        void vscode.window.showWarningMessage(message.text);
    } else {
        void vscode.window.showInformationMessage(message.text);
    }
}

/**
 * `mux: Choose pricing source`: picks where usage cost comes from (pricing.json or a provider such as Weathertop),
 * saves it, and refreshes a remote source at once.
 *
 * @param lifecycle The server lifecycle used to reach the local server.
 */
export async function runChoosePricingSource(lifecycle: MuxServerLifecycle): Promise<void> {
    const client = await connect(lifecycle);
    if (!client) {
        return;
    }

    const [status, providers] = await Promise.all([client.mux.usage.getPricingSource(), client.mux.usage.listPricingProviders({ pageSize: 100 })]);
    const picked = await vscode.window.showQuickPick(
        providers.items.map((p) => ({ label: p.displayName, description: p.name + (p.active ? ' ' + vscode.l10n.t('(current)') : ''), detail: p.description, name: p.name })),
        { placeHolder: pricingSummary(status), title: vscode.l10n.t('Choose pricing source') },
    );
    if (!picked || picked.name === status.source) {
        return;
    }

    const next = await vscode.window.withProgress(
        { location: vscode.ProgressLocation.Notification, title: vscode.l10n.t('Refreshing prices…') },
        () => client.mux.usage.setPricingSource({ source: picked.name, refresh: true }),
    );
    if (next.lastError) {
        void vscode.window.showWarningMessage(pricingSummary(next));
    } else {
        void vscode.window.showInformationMessage(pricingSummary(next));
    }
}

async function connect(lifecycle: MuxServerLifecycle) {
    try {
        return await lifecycle.getClient(new vscode.CancellationTokenSource().token);
    } catch (error) {
        void vscode.window.showErrorMessage(vscode.l10n.t('mux is not running: {0}', String((error as Error).message ?? error)));
        return undefined;
    }
}
