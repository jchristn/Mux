import * as crypto from 'crypto';
import * as vscode from 'vscode';
import { PALETTE_UPDATE_SCRIPT, paletteStyleTag } from '../theme/palette';
import { PaletteService } from '../theme/PaletteService';
import { USAGE_CAPTURE_SCRIPT } from './usageCaptureScript';
import { USAGE_DIMENSIONS, UsageDimensionKey } from './usageCharts';
import { USAGE_CHARTS_SCRIPT } from './usageChartsScript';
import { USAGE_CONTROLS_SCRIPT } from './usageControlsScript';
import { USAGE_DRILL_SCRIPT } from './usageDrillScript';
import { USAGE_STYLES } from './usageStyles';

/** The full HTML for the usage webview: the page shell, its styles, script and localized strings, with a fresh CSP nonce. */
export function renderUsageHtml(): string {
    const nonce = crypto.randomBytes(16).toString('hex');
    // img-src data: lets Save PNG rasterize the chart (an SVG data: URL drawn onto a canvas).
    const csp = `default-src 'none'; style-src 'nonce-${nonce}'; script-src 'nonce-${nonce}'; img-src data:;`;
    const dimensionLabels: Record<UsageDimensionKey, string> = {
        model: vscode.l10n.t('Model'),
        endpoint: vscode.l10n.t('Endpoint'),
        provider: vscode.l10n.t('Provider'),
        callkind: vscode.l10n.t('Call kind'),
    };
    const strings = JSON.stringify({
        title: vscode.l10n.t('Usage'),
        disabled: vscode.l10n.t('Usage telemetry is disabled or unavailable.'),
        refreshPricing: vscode.l10n.t('Refresh prices'),
        empty: vscode.l10n.t('No usage in this range.'),
        tabs: {
            calls: vscode.l10n.t('Calls'),
            tokens: vscode.l10n.t('Tokens'),
            split: {
                tokens: vscode.l10n.t('Tokens by {0}', '{0}'),
                calls: vscode.l10n.t('Calls by {0}', '{0}'),
                cost: vscode.l10n.t('Cost by {0}', '{0}'),
            },
            cost: vscode.l10n.t('Cost'),
            latency: vscode.l10n.t('Latency'),
            ttft: vscode.l10n.t('TTFT'),
            streaming: vscode.l10n.t('Streaming'),
            throughput: vscode.l10n.t('Throughput'),
            breakdown: vscode.l10n.t('Usage by {0}', '{0}'),
            heatmap: vscode.l10n.t('Heatmap'),
        },
        legend: {
            input: vscode.l10n.t('Prompt'), cached: vscode.l10n.t('Cached'), output: vscode.l10n.t('Output'),
            ok: vscode.l10n.t('Succeeded'), failed: vscode.l10n.t('Failed'), errorRate: vscode.l10n.t('Error rate'),
            less: vscode.l10n.t('Less'), more: vscode.l10n.t('More'), none: vscode.l10n.t('No usage'),
        },
        ranges: {
            hour: vscode.l10n.t('Hour'), day: vscode.l10n.t('Day'), week: vscode.l10n.t('Week'), month: vscode.l10n.t('Month'),
            quarter: vscode.l10n.t('Quarter'), year: vscode.l10n.t('Year'), all: vscode.l10n.t('All'),
        },
        filters: { allEndpoints: vscode.l10n.t('All endpoints'), allModels: vscode.l10n.t('All models') },
        dimensionTitle: vscode.l10n.t('Split by'),
        dimensions: USAGE_DIMENSIONS.map((d) => ({ key: d, label: dimensionLabels[d] })),
        metricTitle: vscode.l10n.t('Metric'),
        metrics: [
            { key: 'tokens', label: vscode.l10n.t('Tokens') },
            { key: 'calls', label: vscode.l10n.t('Calls') },
            { key: 'cost', label: vscode.l10n.t('Cost') },
        ],
        modeTitle: vscode.l10n.t('Chart style'),
        modes: { bars: vscode.l10n.t('Bars'), lines: vscode.l10n.t('Lines') },
        exportCsv: vscode.l10n.t('Export CSV'),
        exportCsvTip: vscode.l10n.t('Save the data of this chart as a CSV file'),
        savePng: vscode.l10n.t('Save PNG'),
        savePngTip: vscode.l10n.t('Save this chart as a PNG image'),
        noExport: vscode.l10n.t('This chart has no data to export.'),
        failureReasons: vscode.l10n.t('Failure reasons'),
        noFailures: vscode.l10n.t('No failures in this range.'),
        heatmapTitle: vscode.l10n.t('Token activity heatmap'),
        heatmapHint: vscode.l10n.t('Click a cell, or focus it and press Enter, to list its calls.'),
        chartHint: vscode.l10n.t('Usage chart. Use the Left and Right arrow keys to choose a bucket and Enter to list its calls.'),
        clickHint: vscode.l10n.t('Click a column, or focus the chart and press Enter, to list the calls in that bucket.'),
        loadingCalls: vscode.l10n.t('Loading calls…'),
        close: vscode.l10n.t('Close'),
        columns: [vscode.l10n.t('Time'), vscode.l10n.t('Model'), vscode.l10n.t('Endpoint'), vscode.l10n.t('Tokens'), vscode.l10n.t('Latency'), vscode.l10n.t('Status')],
    });

    return `<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="UTF-8" />
<meta http-equiv="Content-Security-Policy" content="${csp}" />
<style nonce="${nonce}">
${USAGE_STYLES}
</style>
${paletteStyleTag(nonce, PaletteService.css)}
</head>
<body>
<h1 id="title"></h1>
<div class="bar">
  <div class="seg" id="ranges" role="group"></div>
  <select id="endpoint" title="Endpoint"></select>
  <select id="model" title="Model"></select>
</div>
<div class="kpis" id="kpis"></div>
<div class="pricing hidden" id="pricing"><span id="pricingText"></span><button class="tool" id="pricingRefresh"></button></div>
<div class="chart-head">
  <div class="seg" id="metrics" role="tablist"></div>
  <div class="tools">
    <select id="splitMetric"></select>
    <select id="dimension"></select>
    <div class="seg" id="mode" role="group"></div>
    <button class="tool" id="exportCsv"></button>
    <button class="tool" id="exportPng"></button>
  </div>
</div>
<div id="capture">
<div id="chart"></div>
<div class="legend" id="legend"></div>
</div>
<div class="hint" id="hint"></div>
<div id="aside"></div>
<div class="drill hidden" id="drill">
  <div class="drill-head"><h2 id="drillTitle"></h2><button class="drill-close" id="drillClose">×</button></div>
  <div class="hint" id="drillNote"></div>
  <div class="table-wrap"><table id="drillTable"></table></div>
</div>
<div class="sr" id="live" aria-live="polite"></div>
<script nonce="${nonce}">
${PALETTE_UPDATE_SCRIPT}
  const vscode = acquireVsCodeApi();
  const S = ${strings};
${USAGE_CONTROLS_SCRIPT}

${USAGE_CHARTS_SCRIPT}

${USAGE_CAPTURE_SCRIPT}

${USAGE_DRILL_SCRIPT}
</script>
</body>
</html>`;
}
