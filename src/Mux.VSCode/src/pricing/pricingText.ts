import * as vscode from 'vscode';
import type { PricingRefreshResult, PricingSourceStatus } from '@mux/sdk/rest';

/**
 * One line describing the pricing source: where usage cost comes from and how fresh the prices are.
 *
 * @param status The pricing source status from `GET /v3.0/api/pricing/source`.
 * @returns The localized summary.
 */
export function pricingSummary(status: PricingSourceStatus): string {
    if (!status.remote) {
        return vscode.l10n.t('Pricing source: {0}. Prices come from pricing.json.', status.displayName);
    }

    let text = status.fetchedUtc
        ? vscode.l10n.t('Pricing source: {0}. {1} prices, fetched {2}.', status.displayName, String(status.providerModelCount), new Date(status.fetchedUtc).toLocaleString())
        : vscode.l10n.t('Pricing source: {0}. Not fetched yet; pricing.json applies.', status.displayName);
    if (status.stale) {
        text += ' ' + vscode.l10n.t('The prices are older than the refresh interval.');
    }
    if (status.lastError) {
        text += ' ' + vscode.l10n.t('Last refresh failed: {0}', status.lastError);
    }
    return text;
}

/**
 * The message shown after a refresh.
 *
 * @param result The refresh outcome from `POST /v3.0/api/pricing/refresh`.
 * @returns The localized message, and whether it reports a failure.
 */
export function refreshMessage(result: PricingRefreshResult): { text: string; failed: boolean } {
    if (result.skipped) {
        return { text: vscode.l10n.t('The pricing source is pricing.json; there is nothing to refresh.'), failed: false };
    }
    if (result.success) {
        return { text: vscode.l10n.t('Refreshed {0}: {1} model prices.', result.source, String(result.modelCount)), failed: false };
    }
    return { text: vscode.l10n.t('Pricing refresh failed: {0} The last good prices stay in use.', result.message), failed: true };
}
