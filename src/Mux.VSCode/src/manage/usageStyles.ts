/**
 * The usage webview's style sheet, placed in the page's nonced `<style>` element by usageHtml.ts.
 */
export const USAGE_STYLES = `  body { font-family: var(--vscode-font-family); color: var(--vscode-foreground); padding: 18px; }
  h1 { font-size: 1.3em; margin: 0 0 14px; }
  h2 { font-size: 1em; margin: 18px 0 8px; }
  .bar { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; margin-bottom: 16px; }
  .seg { display: inline-flex; flex-wrap: wrap; border: 1px solid var(--vscode-panel-border); border-radius: 6px; overflow: hidden; }
  .seg button { background: var(--vscode-button-secondaryBackground); color: var(--vscode-button-secondaryForeground); border: none; padding: 5px 12px; cursor: pointer; }
  .seg button.active { background: var(--vscode-button-background); color: var(--vscode-button-foreground); }
  button:focus-visible, select:focus-visible, svg:focus-visible, .hm:focus-visible { outline: 1px solid var(--vscode-focusBorder); outline-offset: 1px; }
  .hm.sel { outline: 2px solid var(--vscode-foreground); outline-offset: 0; }
  select { background: var(--vscode-dropdown-background); color: var(--vscode-dropdown-foreground); border: 1px solid var(--vscode-dropdown-border, var(--vscode-panel-border)); border-radius: 6px; padding: 5px 8px; cursor: pointer; }
  .pricing { display: flex; gap: 10px; align-items: center; flex-wrap: wrap; margin: -8px 0 16px; color: var(--vscode-descriptionForeground); }
  .pricing.warn { color: var(--vscode-editorWarning-foreground, var(--vscode-descriptionForeground)); }
  .kpis { display: grid; grid-template-columns: repeat(auto-fit, minmax(120px, 1fr)); gap: 10px; margin-bottom: 20px; }
  .kpi { border: 1px solid var(--vscode-panel-border); border-radius: 8px; padding: 12px; background: var(--vscode-editorWidget-background, var(--vscode-editor-background)); }
  .kpi .k-label { font-size: 0.8em; color: var(--vscode-descriptionForeground); }
  .kpi .k-value { font-size: 1.4em; font-weight: 600; margin-top: 4px; font-variant-numeric: tabular-nums; }
  .chart-head { display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap; margin-bottom: 8px; }
  .hidden { display: none !important; }
  svg { width: 100%; height: 455px; display: block; }
  svg.time { cursor: pointer; }
  .hit { fill: transparent; }
  .cursor { fill: var(--vscode-list-hoverBackground, var(--vscode-editor-selectionBackground)); opacity: 0.6; }
  .cursor.selected { fill: var(--vscode-editor-selectionBackground, var(--vscode-list-activeSelectionBackground)); opacity: 0.8; }
  .grid { stroke: var(--vscode-panel-border); stroke-opacity: 0.4; }
  .bar-primary { fill: var(--vscode-charts-green, var(--vscode-textLink-foreground)); }
  .bar-input { fill: var(--vscode-charts-blue, #4c8bf5); }
  .bar-cached { fill: var(--vscode-charts-yellow, #d7a100); }
  .bar-output { fill: var(--vscode-charts-green, #3fb950); }
  .bar-ok { fill: var(--vscode-charts-green, #3fb950); }
  .bar-failed { fill: var(--vscode-charts-red, #e5534b); }
  /* Lines mode: one 2px line per series in the series color (not stacked), with point markers on short series. */
  .ln { fill: none !important; stroke-width: 2; stroke-linejoin: round; stroke-linecap: round; pointer-events: none; }
  .pt { pointer-events: none; }
  .ln.bar-primary, .ln.bar-ok, .ln.bar-output, .ln.s3 { stroke: var(--vscode-charts-green, #3fb950); }
  .ln.bar-input, .ln.s0 { stroke: var(--vscode-charts-blue, #4c8bf5); }
  .ln.bar-cached, .ln.s4 { stroke: var(--vscode-charts-yellow, #d7a100); }
  .ln.bar-failed, .ln.s5 { stroke: var(--vscode-charts-red, #e5534b); }
  .ln.s1 { stroke: var(--vscode-charts-orange, #d18616); }
  .ln.s2 { stroke: var(--vscode-charts-purple, #a371f7); }
  .ln.sother { stroke: var(--vscode-disabledForeground, #8b8b8b); }
  .s0 { fill: var(--vscode-charts-blue, #4c8bf5); background: var(--vscode-charts-blue, #4c8bf5); }
  .s1 { fill: var(--vscode-charts-orange, #d18616); background: var(--vscode-charts-orange, #d18616); }
  .s2 { fill: var(--vscode-charts-purple, #a371f7); background: var(--vscode-charts-purple, #a371f7); }
  .s3 { fill: var(--vscode-charts-green, #3fb950); background: var(--vscode-charts-green, #3fb950); }
  .s4 { fill: var(--vscode-charts-yellow, #d7a100); background: var(--vscode-charts-yellow, #d7a100); }
  .s5 { fill: var(--vscode-charts-red, #e5534b); background: var(--vscode-charts-red, #e5534b); }
  .sother { fill: var(--vscode-disabledForeground, #8b8b8b); background: var(--vscode-disabledForeground, #8b8b8b); }
  .candle-wick { stroke: var(--vscode-descriptionForeground); stroke-width: 1; }
  .candle-box { fill: var(--vscode-charts-green, var(--vscode-textLink-foreground)); opacity: 0.55; }
  .candle-avg { stroke: var(--vscode-foreground); stroke-width: 1.5; }
  .candle-p99 { stroke: var(--vscode-charts-red, #e5534b); stroke-width: 1.5; }
  .axis { stroke: var(--vscode-panel-border); }
  .axis-label { fill: var(--vscode-descriptionForeground); font-size: 10px; }
  .legend { display: flex; flex-wrap: wrap; gap: 14px; font-size: 0.82em; color: var(--vscode-descriptionForeground); margin-top: 8px; }
  .legend .sw { display: inline-block; width: 10px; height: 10px; border-radius: 2px; margin-right: 5px; vertical-align: middle; }
  .hint { font-size: 0.8em; color: var(--vscode-descriptionForeground); margin-top: 6px; }
  .muted { color: var(--vscode-descriptionForeground); padding: 30px 0; text-align: center; }
  .reasons { list-style: none; padding: 0; margin: 0; max-width: 520px; }
  .reasons li { display: flex; justify-content: space-between; gap: 12px; padding: 4px 0; border-bottom: 1px solid var(--vscode-panel-border); font-variant-numeric: tabular-nums; }
  .reasons code { font-family: var(--vscode-editor-font-family); color: var(--vscode-charts-red, var(--vscode-errorForeground)); }
  .brows { display: grid; grid-template-columns: minmax(80px, 220px) 1fr; gap: 6px 12px; align-items: center; padding: 6px 0; }
  .brow-label { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; font-size: 0.9em; }
  .brow-track { display: flex; flex-direction: column; gap: 2px; }
  .brow-bar { display: flex; height: 14px; border-radius: 3px; overflow: hidden; }
  .brow-bar span { display: block; height: 100%; }
  .brow-bar .input { background: var(--vscode-charts-blue, #4c8bf5); }
  .brow-bar .cached { background: var(--vscode-charts-yellow, #d7a100); }
  .brow-bar .output { background: var(--vscode-charts-green, #3fb950); }
  .brow-bar .single { background: var(--vscode-charts-blue, #4c8bf5); }
  .tools { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; }
  .tool { background: var(--vscode-button-secondaryBackground); color: var(--vscode-button-secondaryForeground); border: 1px solid var(--vscode-panel-border); border-radius: 6px; padding: 5px 10px; cursor: pointer; }
  .tool:hover:not(:disabled) { background: var(--vscode-button-secondaryHoverBackground, var(--vscode-button-secondaryBackground)); }
  .tool:disabled { opacity: 0.5; cursor: default; }
  .brow-text { font-size: 0.78em; color: var(--vscode-descriptionForeground); font-variant-numeric: tabular-nums; }
  .heatmap { display: grid; gap: 3px; margin: 10px 0 6px; align-items: center; justify-content: start; max-width: 100%; overflow-x: auto; overflow-y: hidden; }
  .hm-cap { font-size: 0.85em; color: var(--vscode-descriptionForeground); margin-top: 2px; }
  .hm-y { font-size: 11px; color: var(--vscode-descriptionForeground); white-space: nowrap; padding-inline-end: 8px; line-height: 1; align-self: center; font-variant-numeric: tabular-nums; }
  .hm-x { display: flex; min-width: 0; font-size: 11px; color: var(--vscode-descriptionForeground); white-space: nowrap; line-height: 1; padding-bottom: 3px; font-variant-numeric: tabular-nums; }
  .hm-x > span { flex: none; }
  .heatmap .hm { height: calc(100% - 1px); cursor: pointer; }
  /* Heatmap shades 1-4 (low to high): one green hue, validated for monotone lightness, visible steps, and >= 2:1
     contrast for the step nearest the background. Light themes go light to dark, dark themes dark to bright. No
     usage is a solid neutral grey (never white, never a border): #e3e7eb on light themes, #2e3640 on dark ones. */
  .hm { border-radius: 3px; --hm0: #e3e7eb; --hm1: #6cc596; --hm2: #35a571; --hm3: #17784f; --hm4: #0a4d33; }
  body.vscode-dark .hm, body.vscode-high-contrast:not(.vscode-high-contrast-light) .hm { --hm0: #2e3640; --hm1: #1f6b48; --hm2: #2f9a66; --hm3: #4fc98a; --hm4: #9be8bd; }
  .hm.l0 { background: var(--hm0); }
  .hm.l1 { background: var(--hm1); }
  .hm.l2 { background: var(--hm2); }
  .hm.l3 { background: var(--hm3); }
  .hm.l4 { background: var(--hm4); }
  .hm-key { display: inline-flex; gap: 3px; vertical-align: middle; margin: 0 4px; }
  .hm-key .hm { width: 10px; height: 10px; display: inline-block; }
  .drill { margin-top: 18px; border: 1px solid var(--vscode-panel-border); border-radius: 8px; padding: 10px 12px; }
  .drill-head { display: flex; justify-content: space-between; align-items: center; gap: 8px; }
  .drill-head h2 { margin: 0; }
  .drill-close { background: transparent; color: var(--vscode-foreground); border: none; cursor: pointer; font-size: 1.2em; line-height: 1; padding: 2px 6px; border-radius: 4px; }
  .drill-close:hover { background: var(--vscode-toolbar-hoverBackground, var(--vscode-list-hoverBackground)); }
  table { width: 100%; border-collapse: collapse; margin-top: 8px; font-size: 0.88em; }
  th, td { text-align: left; padding: 4px 8px; border-bottom: 1px solid var(--vscode-panel-border); white-space: nowrap; }
  th { color: var(--vscode-descriptionForeground); font-weight: 600; }
  td.num, th.num { text-align: right; font-variant-numeric: tabular-nums; }
  td.fail { color: var(--vscode-errorForeground, var(--vscode-charts-red)); }
  .table-wrap { overflow-x: auto; }
  .sr { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }`;
