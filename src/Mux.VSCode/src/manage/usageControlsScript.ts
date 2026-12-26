/**
 * The first part of the usage webview's script: the page state, the toolbar (range, filters, split dimension, metric,
 * lines/bars, export buttons, tabs), the KPI cards, the pricing line, and the value formatting and legend the charts
 * share. The parts run as one script in the order usageHtml.ts joins them, after `vscode` and `S` (the localized
 * strings) are declared.
 */
export const USAGE_CONTROLS_SCRIPT = `  const NS = 'http://www.w3.org/2000/svg';
  const TABS = ['calls','tokens','split','cost','latency','ttft','streaming','throughput','breakdown','heatmap'];
  const TIME_TABS = { calls: 1, tokens: 1, split: 1, cost: 1, latency: 1, ttft: 1, streaming: 1, throughput: 1 };
  const DIST_TABS = { latency: 1, ttft: 1, streaming: 1, throughput: 1 };
  const STACK_TABS = { calls: 1, tokens: 1, split: 1, cost: 1 };
  const SERIES_COLORS = ['blue','orange','purple','green','yellow','red'];
  let current = null;
  let metric = 'tokens';
  let range = 'day';
  let endpoint = '';
  let model = '';
  let dimension = 'model';
  let splitMetric = 'tokens'; // what the "<Metric> by" chart shows and the "Usage by" bars sort by
  let mode = 'bars';          // stacked bars or one line per series on the stacked over-time charts
  let exportable = false;     // whether the drawn chart has data (export is disabled otherwise)
  let cursor = -1;      // bucket the keyboard cursor is on
  let selected = -1;    // bucket whose calls the drill-down table shows
  let selectedWindow = null; // start of the heatmap cell whose calls the drill-down table shows
  let drillSeq = 0;
  let plot = null;      // geometry of the drawn over-time chart

  document.getElementById('title').textContent = S.title;
  document.getElementById('drillClose').setAttribute('aria-label', S.close);
  document.getElementById('drillClose').title = S.close;

  function reload(){ vscode.postMessage({ type: 'reload', range: range, endpoint: endpoint, model: model, dimension: dimension, splitMetric: splitMetric, mode: mode }); }
  function savePrefs(){ vscode.postMessage({ type: 'prefs', splitMetric: splitMetric, mode: mode }); }

  const rangesEl = document.getElementById('ranges');
  ['hour','day','week','month','quarter','year','all'].forEach(function(r){
    const b = document.createElement('button');
    b.textContent = S.ranges[r]; b.dataset.range = r;
    if (r === range) b.classList.add('active');
    b.addEventListener('click', function(){ range = r; syncActive(rangesEl, 'range', r); reload(); });
    rangesEl.appendChild(b);
  });

  const endpointEl = document.getElementById('endpoint');
  const modelEl = document.getElementById('model');
  endpointEl.addEventListener('change', function(){ endpoint = endpointEl.value; reload(); });
  modelEl.addEventListener('change', function(){ model = modelEl.value; reload(); });

  const dimensionEl = document.getElementById('dimension');
  dimensionEl.title = S.dimensionTitle;
  dimensionEl.setAttribute('aria-label', S.dimensionTitle);
  S.dimensions.forEach(function(d){
    const opt = document.createElement('option'); opt.value = d.key; opt.textContent = d.label; dimensionEl.appendChild(opt);
  });
  dimensionEl.addEventListener('change', function(){ dimension = dimensionEl.value; labelTabs(); reload(); });

  const splitMetricEl = document.getElementById('splitMetric');
  splitMetricEl.title = S.metricTitle;
  splitMetricEl.setAttribute('aria-label', S.metricTitle);
  S.metrics.forEach(function(m){
    const opt = document.createElement('option'); opt.value = m.key; opt.textContent = m.label; splitMetricEl.appendChild(opt);
  });
  splitMetricEl.addEventListener('change', function(){ splitMetric = splitMetricEl.value; labelTabs(); savePrefs(); draw(); });

  const modeEl = document.getElementById('mode');
  modeEl.setAttribute('aria-label', S.modeTitle);
  ['bars','lines'].forEach(function(k){
    const b = document.createElement('button');
    b.textContent = S.modes[k]; b.dataset.mode = k; b.setAttribute('aria-pressed', k === mode ? 'true' : 'false');
    if (k === mode) b.classList.add('active');
    b.addEventListener('click', function(){ mode = k; syncMode(); savePrefs(); draw(); });
    modeEl.appendChild(b);
  });
  function syncMode(){
    syncActive(modeEl, 'mode', mode);
    Array.prototype.forEach.call(modeEl.children, function(c){ c.setAttribute('aria-pressed', c.dataset.mode === mode ? 'true' : 'false'); });
  }

  const exportCsvEl = document.getElementById('exportCsv');
  const exportPngEl = document.getElementById('exportPng');
  exportCsvEl.textContent = S.exportCsv; exportCsvEl.title = S.exportCsvTip;
  exportPngEl.textContent = S.savePng; exportPngEl.title = S.savePngTip;
  exportCsvEl.addEventListener('click', function(){ if (exportable) vscode.postMessage({ type: 'exportCsv', tab: metric, splitMetric: splitMetric, mode: mode }); });
  exportPngEl.addEventListener('click', function(){
    if (!exportable) return;
    chartPng(function(url){ if (url) vscode.postMessage({ type: 'exportPng', tab: metric, splitMetric: splitMetric, mode: mode, dataUrl: url }); });
  });

  function splitSeries(){ return (current && current.splits && current.splits[splitMetric]) || (current && current.split) || []; }
  function breakdownRows(){ return (current && current.breakdowns && current.breakdowns[splitMetric]) || (current && current.breakdown) || []; }

  function dimensionLabel(){
    const d = S.dimensions.filter(function(x){ return x.key === dimension; })[0];
    return d ? d.label : dimension;
  }

  // (Re)fills a filter <select> with an "all" sentinel plus the distinct values, preserving the selection.
  function fillSelect(el, allLabel, values, sel){
    el.textContent = '';
    const opts = [{ v: '', t: allLabel }].concat((values || []).map(function(v){ return { v: v, t: v }; }));
    opts.forEach(function(o){
      const opt = document.createElement('option');
      opt.value = o.v; opt.textContent = o.t;
      if (o.v === sel) opt.selected = true;
      el.appendChild(opt);
    });
  }

  const metricsEl = document.getElementById('metrics');
  TABS.forEach(function(m){
    const b = document.createElement('button');
    b.dataset.metric = m; b.setAttribute('role', 'tab');
    if (m === metric) b.classList.add('active');
    b.addEventListener('click', function(){ metric = m; syncActive(metricsEl, 'metric', m); draw(); });
    metricsEl.appendChild(b);
  });
  function labelTabs(){
    Array.prototype.forEach.call(metricsEl.children, function(b){
      const label = b.dataset.metric === 'split' ? S.tabs.split[splitMetric] : S.tabs[b.dataset.metric];
      b.textContent = label.replace('{0}', dimensionLabel());
    });
  }
  labelTabs();

  function syncActive(container, attr, value){
    Array.prototype.forEach.call(container.children, function(c){
      const on = c.dataset[attr] === value;
      c.classList.toggle('active', on);
      if (c.getAttribute('role') === 'tab') c.setAttribute('aria-selected', on ? 'true' : 'false');
    });
  }

  function svgEl(name, attrs){
    const e = document.createElementNS(NS, name);
    for (const k in attrs) { e.setAttribute(k, attrs[k]); }
    return e;
  }
  function titled(node, text){ const t = svgEl('title', {}); t.textContent = text; node.appendChild(t); return node; }

  // The pricing source line under the KPIs; Refresh shows only for a provider source.
  function renderPricing(p){
    const el = document.getElementById('pricing'), btn = document.getElementById('pricingRefresh');
    el.classList.toggle('hidden', !p); if (!p) return;
    el.classList.toggle('warn', !!p.warning);
    document.getElementById('pricingText').textContent = p.text;
    btn.textContent = S.refreshPricing; btn.classList.toggle('hidden', !p.refreshable);
  }
  document.getElementById('pricingRefresh').addEventListener('click', function(){ vscode.postMessage({ type: 'refreshPricing' }); });

  function renderKpis(kpis){
    const el = document.getElementById('kpis'); el.textContent = '';
    kpis.forEach(function(k){
      const card = document.createElement('div'); card.className = 'kpi';
      const l = document.createElement('div'); l.className = 'k-label'; l.textContent = k.label;
      const v = document.createElement('div'); v.className = 'k-value'; v.textContent = k.value;
      card.appendChild(l); card.appendChild(v); el.appendChild(card);
    });
  }

  function compact(v){ v = Math.max(0, v || 0); if (v >= 1e9) return (v/1e9).toFixed(1) + 'B'; if (v >= 1e6) return (v/1e6).toFixed(1) + 'M'; if (v >= 1e3) return (v/1e3).toFixed(1) + 'K'; return String(Math.round(v)); }
  // The value kind of the current tab: the "<Metric> by" chart takes its metric's kind.
  function valueKind(){ return metric === 'split' ? splitMetric : metric; }
  function fmtVal(v){
    const k = valueKind();
    if (k === 'cost') return '$' + v.toFixed(4);
    if (k === 'throughput') return Math.round(v) + ' t/s';
    if (k === 'calls' || k === 'tokens') return String(Math.round(v));
    return Math.round(v) + ' ms';
  }
  function axisVal(v){
    const k = valueKind();
    if (k === 'cost') return '$' + v.toFixed(2);
    if (k === 'throughput') return Math.round(v) + ' t/s';
    if (k === 'calls') return String(Math.round(v));
    if (k === 'tokens') return compact(v);
    return Math.round(v) + ' ms';
  }

  function setLegend(items){
    const el = document.getElementById('legend'); el.textContent = '';
    (items || []).forEach(function(it){
      const span = document.createElement('span');
      const sw = document.createElement('span'); sw.className = 'sw' + (it.cls ? ' ' + it.cls : '');
      if (it.color) sw.style.background = it.color;
      span.appendChild(sw); span.appendChild(document.createTextNode(it.label));
      el.appendChild(span);
    });
  }`;
