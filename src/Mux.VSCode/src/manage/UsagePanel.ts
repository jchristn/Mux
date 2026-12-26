import * as os from 'os';
import * as vscode from 'vscode';
import { PaletteService } from '../theme/PaletteService';
import { ApiClient } from '../api/ApiClient';
import { UsageBreakdownRow, UsageErrorCount, UsageHeatmap, UsageSeries } from '../api/types';
import { MuxServerLifecycle } from '../server/lifecycle';
import { runRefreshPricing } from '../pricing/pricingCommands';
import { PricingSourceLine, pricingSourceLine } from '../pricing/pricingText';
import { logError } from '../util/logger';
import {
    SPLIT_TOP,
    UsageChartModeKey,
    UsageDimensionKey,
    UsageSplitMetricKey,
    callParts,
    eventsQuery,
    failureReasons,
    formatCount,
    formatPercent,
    normalizeChartMode,
    normalizeDimension,
    normalizeRange,
    normalizeSplitMetric,
    usageCsv,
    usageCsvTable,
    usageExportChartName,
    usageExportFileName,
} from './usageCharts';
import { renderUsageHtml } from './usageHtml';
import { DrillPayload, LoadedData, PanelMessage, UsagePayload } from './usagePanelTypes';
import { eventRow, usageChartsPayload, usageHeatmapPayload, windowLabel } from './usagePayload';

/**
 * The native usage dashboard: KPIs and over-time charts drawn from the server's usage telemetry, so the cost and
 * performance view the web dashboard and desktop app give is available in the editor. The extension host fetches
 * the data (the webview cannot reach the authenticated server itself) and posts it in; the webview renders
 * hand-rolled SVG (no charting library) and switches tabs, ranges, filters and the split dimension. Clicking
 * (or pressing Enter on) a column of an over-time chart lists that bucket's calls under the chart.
 */
export class UsagePanel {
    private static current: vscode.WebviewPanel | undefined;
    private static lifecycle: MuxServerLifecycle | undefined;
    private static range = 'day';
    private static endpoint = '';
    private static model = '';
    private static dimension: UsageDimensionKey = 'model';
    private static splitMetric: UsageSplitMetricKey = 'tokens';
    private static mode: UsageChartModeKey = 'bars';
    private static loaded: LoadedData | undefined;
    private static loadSeq = 0;

    /**
     * Opens (or reveals) the usage panel and loads the last-used range (Day at first).
     *
     * @param lifecycle The server lifecycle used to obtain a client.
     */
    public static show(lifecycle: MuxServerLifecycle): void {
        UsagePanel.lifecycle = lifecycle;
        if (UsagePanel.current) {
            UsagePanel.current.reveal();
            void UsagePanel.load();
            return;
        }

        const panel = vscode.window.createWebviewPanel('muxUsage', vscode.l10n.t('mux Usage'), vscode.ViewColumn.Active, {
            enableScripts: true,
            retainContextWhenHidden: true,
        });
        panel.webview.html = renderUsageHtml();
        panel.webview.onDidReceiveMessage((message: PanelMessage) => {
            if (message.type === 'reload') {
                UsagePanel.range = normalizeRange(message.range);
                UsagePanel.endpoint = message.endpoint ?? '';
                UsagePanel.model = message.model ?? '';
                UsagePanel.dimension = normalizeDimension(message.dimension);
                UsagePanel.rememberPrefs(message);
                void UsagePanel.load();
            } else if (message.type === 'refreshPricing') {
                void runRefreshPricing(lifecycle).then(() => UsagePanel.load());
            } else if (message.type === 'prefs') {
                UsagePanel.rememberPrefs(message);
            } else if (message.type === 'drill' && typeof message.from === 'number' && typeof message.to === 'number') {
                void UsagePanel.drill(message.from, message.to, message.seq ?? 0);
            } else if (message.type === 'exportCsv') {
                UsagePanel.rememberPrefs(message);
                void UsagePanel.exportCsv(message.tab ?? '');
            } else if (message.type === 'exportPng') {
                UsagePanel.rememberPrefs(message);
                void UsagePanel.exportPng(message.tab ?? '', message.dataUrl ?? '');
            }
        });
        const paletteSub = PaletteService.subscribe((css) => void panel.webview.postMessage({ type: 'muxPalette', css }));
        panel.onDidDispose(() => {
            paletteSub.dispose();
            UsagePanel.current = undefined;
        });
        UsagePanel.current = panel;
        void UsagePanel.load();
    }

    // Keeps the webview's metric and lines/bars choices for this session (restored when the panel reopens).
    private static rememberPrefs(message: PanelMessage): void {
        if (message.splitMetric !== undefined) {
            UsagePanel.splitMetric = normalizeSplitMetric(message.splitMetric);
        }
        if (message.mode !== undefined) {
            UsagePanel.mode = normalizeChartMode(message.mode);
        }
    }

    // The folder the save dialog starts in: the first workspace folder, else the home directory.
    private static exportUri(name: string): vscode.Uri {
        const folder = vscode.workspace.workspaceFolders?.[0]?.uri ?? vscode.Uri.file(os.homedir());
        return vscode.Uri.joinPath(folder, name);
    }

    // Writes the CSV of one chart tab (built from the last load) to a file the user picks.
    private static async exportCsv(tab: string): Promise<void> {
        const data = UsagePanel.loaded;
        const table = data
            ? usageCsvTable(tab, {
                range: data.range, metric: UsagePanel.splitMetric, dimension: data.dimension, buckets: data.buckets, split: data.split,
                breakdown: data.breakdown, heatmap: data.heatmap, fromUnixMs: data.summary.fromUnixMs, toUnixMs: data.summary.toUnixMs,
            })
            : null;
        if (!data || !table) {
            void vscode.window.showInformationMessage(vscode.l10n.t('This chart has no data to export.'));
            return;
        }
        const name = usageExportFileName(usageExportChartName(tab, UsagePanel.splitMetric, data.dimension), data.range, 'csv');
        await UsagePanel.save(name, { [vscode.l10n.t('CSV files')]: ['csv'] }, vscode.l10n.t('Export CSV'), Buffer.from(usageCsv(table.header, table.rows), 'utf8'));
    }

    // Writes the PNG the webview rendered (a data: URL) to a file the user picks.
    private static async exportPng(tab: string, dataUrl: string): Promise<void> {
        const match = /^data:image\/png;base64,([A-Za-z0-9+/=]+)$/.exec(dataUrl);
        const data = UsagePanel.loaded;
        if (!match || !data) {
            void vscode.window.showInformationMessage(vscode.l10n.t('This chart has no data to export.'));
            return;
        }
        const name = usageExportFileName(usageExportChartName(tab, UsagePanel.splitMetric, data.dimension), data.range, 'png');
        await UsagePanel.save(name, { [vscode.l10n.t('PNG images')]: ['png'] }, vscode.l10n.t('Save PNG'), Buffer.from(match[1], 'base64'));
    }

    private static async save(name: string, filters: Record<string, string[]>, saveLabel: string, bytes: Uint8Array): Promise<void> {
        const uri = await vscode.window.showSaveDialog({ defaultUri: UsagePanel.exportUri(name), filters, saveLabel });
        if (!uri) {
            return;
        }
        try {
            await vscode.workspace.fs.writeFile(uri, bytes);
            void vscode.window.showInformationMessage(vscode.l10n.t('Saved {0}', uri.fsPath));
        } catch (error) {
            logError('Failed to save a usage export.', error);
            void vscode.window.showErrorMessage(vscode.l10n.t('Could not save {0}: {1}', uri.fsPath, error instanceof Error ? error.message : String(error)));
        }
    }

    // The pricing source line, or null when the server has no pricing route (an older mux) or the call fails.
    private static async pricing(client: ApiClient): Promise<PricingSourceLine | null> {
        try {
            return pricingSourceLine(await client.mux.usage.getPricingSource());
        } catch {
            return null;
        }
    }

    private static async load(): Promise<void> {
        if (!UsagePanel.current || !UsagePanel.lifecycle) {
            return;
        }

        const seq = ++UsagePanel.loadSeq;
        const range = UsagePanel.range;
        const dimension = UsagePanel.dimension;
        try {
            const client: ApiClient = await UsagePanel.lifecycle.getClient(new vscode.CancellationTokenSource().token);
            const endpoint = UsagePanel.endpoint || undefined;
            const model = UsagePanel.model || undefined;
            const [summary, buckets, filters, errors, split, breakdown, heat, pricing] = await Promise.all([
                client.getUsageSummary(range, endpoint, model),
                client.getUsageTimeseries(range, endpoint, model),
                client.getUsageFilters().catch(() => ({ enabled: true, endpoints: [], models: [] })),
                client.getUsageErrors(range, endpoint, model).catch((): UsageErrorCount[] => []),
                client.getUsageSplit(range, dimension, endpoint, model, SPLIT_TOP).catch((): UsageSeries[] => []),
                client.getUsageBreakdown(range, dimension, endpoint, model).catch((): UsageBreakdownRow[] => []),
                client.getUsageHeatmap(range, new Date().getTimezoneOffset(), endpoint, model).catch((): UsageHeatmap | null => null),
                UsagePanel.pricing(client),
            ]);
            if (seq !== UsagePanel.loadSeq || !UsagePanel.current) {
                return;
            }
            UsagePanel.loaded = { range, dimension, summary, buckets, split, breakdown, heatmap: heat };
            const m = summary.metrics;
            const payload: UsagePayload = {
                type: 'usage',
                seq,
                enabled: true,
                range,
                endpoint: UsagePanel.endpoint,
                model: UsagePanel.model,
                dimension,
                splitMetric: UsagePanel.splitMetric,
                mode: UsagePanel.mode,
                endpoints: filters.endpoints ?? [],
                models: filters.models ?? [],
                kpis: [
                    { label: vscode.l10n.t('Calls'), value: formatCount(m.calls) },
                    { label: vscode.l10n.t('Tokens'), value: formatCount(m.totalTokens) },
                    { label: vscode.l10n.t('Cost'), value: `$${(m.costUsd ?? 0).toFixed(4)}` },
                    { label: vscode.l10n.t('Errors'), value: formatCount(m.errors) },
                    { label: vscode.l10n.t('Error rate'), value: formatPercent(callParts(m).errorRate) },
                    { label: vscode.l10n.t('Avg TTFT'), value: `${Math.round(m.avgTtftMs ?? 0)} ms` },
                    { label: vscode.l10n.t('Avg latency'), value: `${Math.round(m.avgTotalMs ?? 0)} ms` },
                ],
                ...usageChartsPayload(range, buckets, split, breakdown, UsagePanel.splitMetric),
                heatmap: usageHeatmapPayload(heat),
                failures: failureReasons(errors),
                pricing,
            };
            await UsagePanel.current.webview.postMessage(payload);
        } catch (error) {
            logError('Failed to load usage.', error);
            if (seq !== UsagePanel.loadSeq || !UsagePanel.current) {
                return;
            }
            UsagePanel.loaded = undefined;
            const none = { tokens: [], calls: [], cost: [] };
            await UsagePanel.current.webview.postMessage({
                type: 'usage', seq, enabled: false, range, endpoint: UsagePanel.endpoint, model: UsagePanel.model, dimension,
                splitMetric: UsagePanel.splitMetric, mode: UsagePanel.mode,
                endpoints: [], models: [], kpis: [], series: [], split: [], breakdown: [], splits: none, breakdowns: none, failures: [], heatmap: usageHeatmapPayload(null), pricing: null,
            });
        }
    }

    // Lists the calls in one bucket's window (with the panel's endpoint/model filters) for the drill-down table.
    private static async drill(from: number, to: number, seq: number): Promise<void> {
        if (!UsagePanel.current || !UsagePanel.lifecycle) {
            return;
        }

        const width = to - from + 1;
        const title = vscode.l10n.t('Calls {0}', windowLabel(from, to, width));
        try {
            const client: ApiClient = await UsagePanel.lifecycle.getClient(new vscode.CancellationTokenSource().token);
            const page = await client.getUsageEvents(eventsQuery({ from, to }, UsagePanel.endpoint || undefined, UsagePanel.model || undefined));
            const rows = page.items.map((e) => eventRow(e, width));
            let note = '';
            if (rows.length === 0) {
                note = vscode.l10n.t('No calls in this bucket.');
            } else if (page.totalCount > rows.length) {
                note = vscode.l10n.t('Showing {0} of {1} calls.', formatCount(rows.length), formatCount(page.totalCount));
            }
            const payload: DrillPayload = { type: 'drill', seq, title, rows, note, error: false };
            await UsagePanel.current?.webview.postMessage(payload);
        } catch (error) {
            logError('Failed to load the calls for a usage bucket.', error);
            const payload: DrillPayload = { type: 'drill', seq, title, rows: [], note: vscode.l10n.t('Could not load the calls for this bucket.'), error: true };
            await UsagePanel.current?.webview.postMessage(payload);
        }
    }
}
