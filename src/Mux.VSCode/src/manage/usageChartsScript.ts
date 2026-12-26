import { heatmapSizes, placeLabels } from './usageCharts';

/**
 * The part of the usage webview's script that draws the charts as hand-rolled SVG and HTML: stacked columns, lines,
 * latency candles, the breakdown bars, and the token heatmap, with their keyboard and click handling. Joined into the
 * page by usageHtml.ts.
 */
export const USAGE_CHARTS_SCRIPT = `  function frame(n){
    const chart = document.getElementById('chart');
    const W = chart.clientWidth || 600, H = 455;
    const padL = 56, padR = 16, padT = 14, padB = 34;
    const svg = svgEl('svg', { viewBox: '0 0 ' + W + ' ' + H });
    const plotW = W - padL - padR, plotH = H - padT - padB;
    return { chart: chart, W: W, H: H, x0: padL, y0: H - padB, plotW: plotW, plotH: plotH, n: n, bw: plotW / n, svg: svg };
  }

  // Y-axis gridlines and value labels (0 → max in quarters) plus the X baseline.
  function drawAxis(f, maxVal){
    [0, 0.25, 0.5, 0.75, 1].forEach(function(frac){
      const yy = f.y0 - frac * f.plotH;
      f.svg.appendChild(svgEl('line', { class: 'grid', x1: f.x0, y1: yy.toFixed(1), x2: (f.x0 + f.plotW).toFixed(1), y2: yy.toFixed(1) }));
      const label = svgEl('text', { class: 'axis-label', x: f.x0 - 6, y: (yy + 3).toFixed(1), 'text-anchor': 'end' });
      label.textContent = axisVal(maxVal * frac);
      f.svg.appendChild(label);
    });
    f.svg.appendChild(svgEl('line', { class: 'axis', x1: f.x0, y1: f.y0, x2: (f.x0 + f.plotW).toFixed(1), y2: f.y0 }));
  }

  // X-axis time labels: up to six, evenly spaced across the buckets.
  function drawXLabels(f, pts){
    const n = pts.length;
    const step = Math.max(1, Math.ceil(n / Math.min(6, n)));
    for (var i = 0; i < n; i += step){
      const cx = f.x0 + i*f.bw + f.bw*0.5;
      const label = svgEl('text', { class: 'axis-label', x: cx.toFixed(1), y: (f.y0 + 16).toFixed(1), 'text-anchor': 'middle' });
      label.textContent = pts[i].xlabel;
      f.svg.appendChild(label);
    }
  }

  // The text of one bucket for its tooltip and the screen-reader announcement on the current tab.
  function bucketText(i){
    const p = current.series[i];
    if (metric === 'calls') return p.label + ' \u2014 ' + S.legend.ok + ': ' + p.ok + ' · ' + S.legend.failed + ': ' + p.failed + ' · ' + S.legend.errorRate + ': ' + p.errorRate;
    if (metric === 'tokens') return p.label + ' \u2014 ' + S.legend.input + ': ' + p.input + ' · ' + S.legend.cached + ': ' + p.cached + ' · ' + S.legend.output + ': ' + p.output;
    if (metric === 'split') return p.label + ' \u2014 ' + splitSeries().map(function(s){ return s.label + ': ' + fmtVal(s.values[i] || 0); }).join(' · ');
    if (metric === 'cost') return p.label + ' \u2014 ' + fmtVal(p.cost);
    const d = p[metric];
    return p.label + ' \u2014 min ' + Math.round(d.min) + ' · avg ' + Math.round(d.avg) + ' · p95 ' + Math.round(d.p95) + ' · p99 ' + Math.round(d.p99) + ' · max ' + Math.round(d.max);
  }

  // The heatmap redraws on resize so its cells keep filling the width and its labels re-thin.
  let heatmapResize = null;
  window.addEventListener('resize', function(){
    if (metric !== 'heatmap' || !current) return;
    clearTimeout(heatmapResize); heatmapResize = setTimeout(function(){ if (metric === 'heatmap') draw(); }, 150);
  });

  function draw(){
    const chart = document.getElementById('chart'); chart.textContent = ''; setLegend([]);
    document.getElementById('aside').textContent = '';
    document.getElementById('hint').textContent = '';
    const byDimension = metric === 'split' || metric === 'breakdown';
    dimensionEl.classList.toggle('hidden', !byDimension);
    splitMetricEl.classList.toggle('hidden', !byDimension);
    modeEl.classList.toggle('hidden', !STACK_TABS[metric]);
    plot = null;
    setExportable(false);
    if (!current || !current.enabled){ return muted(chart, S.disabled); }
    const pts = current.series || [];
    if (metric === 'calls') renderFailures();
    if (metric === 'breakdown') return drawBreakdown();
    if (metric === 'heatmap') return drawHeatmap();
    if (pts.length === 0){ return muted(chart, S.empty); }

    if (metric === 'calls') {
      return drawStack(pts, [
        { cls: 'bar-ok', label: S.legend.ok, values: pts.map(function(p){ return p.ok; }), color: 'var(--vscode-charts-green, #3fb950)' },
        { cls: 'bar-failed', label: S.legend.failed, values: pts.map(function(p){ return p.failed; }), color: 'var(--vscode-charts-red, #e5534b)' },
      ]);
    }
    if (metric === 'tokens') {
      return drawStack(pts, [
        { cls: 'bar-input', label: S.legend.input, values: pts.map(function(p){ return p.input; }), color: 'var(--vscode-charts-blue, #4c8bf5)' },
        { cls: 'bar-cached', label: S.legend.cached, values: pts.map(function(p){ return p.cached; }), color: 'var(--vscode-charts-yellow, #d7a100)' },
        { cls: 'bar-output', label: S.legend.output, values: pts.map(function(p){ return p.output; }), color: 'var(--vscode-charts-green, #3fb950)' },
      ]);
    }
    if (metric === 'split') {
      return drawStack(pts, splitSeries().map(function(s){
        return { cls: s.color < 0 ? 'sother' : 's' + s.color, label: s.label, values: s.values };
      }));
    }
    if (metric === 'cost') {
      return drawStack(pts, [{ cls: 'bar-primary', label: S.tabs.cost, values: pts.map(function(p){ return p.cost; }), noLegend: true }]);
    }
    return drawCandles(pts, metric);
  }

  function muted(chart, text){ setExportable(false); const d = document.createElement('div'); d.className = 'muted'; d.textContent = text; chart.appendChild(d); }
  function setExportable(on){ exportable = !!on; exportCsvEl.disabled = !on; exportPngEl.disabled = !on; }

  // Starts an over-time chart: transparent per-bucket hit areas (whole-column tooltips) and the cursor highlight.
  function beginTime(f){
    f.cursorRect = svgEl('rect', { class: 'cursor', x: 0, y: (f.y0 - f.plotH).toFixed(1), width: f.bw.toFixed(1), height: f.plotH.toFixed(1), visibility: 'hidden' });
    f.svg.appendChild(f.cursorRect);
    for (var i = 0; i < f.n; i++){
      f.svg.appendChild(titled(svgEl('rect', { class: 'hit', x: (f.x0 + i*f.bw).toFixed(1), y: (f.y0 - f.plotH).toFixed(1), width: f.bw.toFixed(1), height: f.plotH.toFixed(1) }), bucketText(i)));
    }
  }

  // Finishes an over-time chart: axis labels, keyboard and click wiring, hint text.
  function endTime(f, pts){
    drawXLabels(f, pts);
    const svg = f.svg;
    svg.classList.add('time');
    svg.setAttribute('tabindex', '0');
    svg.setAttribute('role', 'group');
    svg.setAttribute('aria-label', S.chartHint);
    svg.addEventListener('click', function(e){
      const r = svg.getBoundingClientRect();
      if (r.width <= 0) return;
      const x = (e.clientX - r.left) * (f.W / r.width);
      const i = Math.floor((x - f.x0) / f.bw);
      if (i >= 0 && i < f.n){ cursor = i; openDrill(i); }
    });
    svg.addEventListener('keydown', function(e){
      var i = cursor < 0 ? (selected >= 0 ? selected : f.n - 1) : cursor;
      if (e.key === 'ArrowLeft') i = Math.max(0, i - 1);
      else if (e.key === 'ArrowRight') i = Math.min(f.n - 1, i + 1);
      else if (e.key === 'Home') i = 0;
      else if (e.key === 'End') i = f.n - 1;
      else if (e.key === 'Enter' || e.key === ' '){ e.preventDefault(); if (cursor < 0) cursor = i; openDrill(cursor); return; }
      else return;
      e.preventDefault();
      cursor = i; moveCursor();
      document.getElementById('live').textContent = bucketText(i);
    });
    f.chart.appendChild(svg);
    plot = f;
    moveCursor();
    document.getElementById('hint').textContent = S.clickHint;
  }

  function moveCursor(){
    if (!plot || !plot.cursorRect) return;
    const i = cursor >= 0 ? cursor : selected;
    if (i < 0 || i >= plot.n){ plot.cursorRect.setAttribute('visibility', 'hidden'); return; }
    plot.cursorRect.setAttribute('x', (plot.x0 + i*plot.bw).toFixed(1));
    plot.cursorRect.setAttribute('visibility', 'visible');
    plot.cursorRect.classList.toggle('selected', i === selected);
  }

  // Stacked (or single) columns per bucket, or one line per layer in lines mode; each layer is { cls, label, values[] }.
  function drawStack(pts, layers){
    var max = 0;
    pts.forEach(function(_, i){ var s = 0; layers.forEach(function(l){ s += Math.max(0, l.values[i] || 0); }); max = Math.max(max, s); });
    if (max <= 0){ return muted(document.getElementById('chart'), S.empty); }
    if (mode === 'lines') return drawLines(pts, layers);
    const f = frame(pts.length);
    drawAxis(f, max);
    beginTime(f);
    pts.forEach(function(p, i){
      var y = f.y0;
      layers.forEach(function(l){
        const v = Math.max(0, l.values[i] || 0);
        const h = (v / max) * f.plotH;
        if (h > 0){
          const rect = svgEl('rect', { class: l.cls, x: (f.x0 + i*f.bw + f.bw*0.15).toFixed(1), y: (y - h).toFixed(1), width: (f.bw*0.7).toFixed(1), height: h.toFixed(1) });
          // The Calls segments carry the whole bucket (succeeded, failed, error rate); others name their layer.
          const tip = metric === 'calls' ? bucketText(i) : (layers.length > 1 ? (p.label + ' \u2014 ' + l.label + ': ' + fmtVal(v)) : (p.label + ' \u2014 ' + fmtVal(v)));
          f.svg.appendChild(titled(rect, tip));
          y -= h;
        }
      });
    });
    endTime(f, pts);
    setLegend(layers.filter(function(l){ return !l.noLegend; }).map(function(l){ return { cls: l.color ? '' : l.cls, color: l.color, label: l.label }; }));
    setExportable(true);
  }

  // Lines mode: each layer is its own 2px line through the bucket centers (not stacked, so the y-axis tops out at
  // the largest single value), in the layer's color, with point markers when there are few buckets. The column hit
  // areas from beginTime keep the whole-bucket tooltips and the click/keyboard drill-down.
  function drawLines(pts, layers){
    var max = 0;
    layers.forEach(function(l){ pts.forEach(function(_, i){ max = Math.max(max, l.values[i] || 0); }); });
    const f = frame(pts.length);
    drawAxis(f, max);
    beginTime(f);
    const markers = pts.length <= 48;
    layers.forEach(function(l){
      const xy = pts.map(function(_, i){ return [f.x0 + i*f.bw + f.bw*0.5, f.y0 - (Math.max(0, l.values[i] || 0) / max) * f.plotH]; });
      const d = xy.map(function(q, i){ return (i ? 'L' : 'M') + q[0].toFixed(1) + ' ' + q[1].toFixed(1); }).join(' ');
      f.svg.appendChild(svgEl('path', { class: 'ln ' + l.cls, d: xy.length === 1 ? d + ' h0.01' : d }));
      if (markers) xy.forEach(function(q){ f.svg.appendChild(svgEl('circle', { class: 'pt ' + l.cls, cx: q[0].toFixed(1), cy: q[1].toFixed(1), r: 3 })); });
    });
    endTime(f, pts);
    setLegend(layers.filter(function(l){ return !l.noLegend; }).map(function(l){ return { cls: l.color ? '' : l.cls, color: l.color, label: l.label }; }));
    setExportable(true);
  }

  function drawCandles(pts, key){
    const max = pts.reduce(function(a,p){ return Math.max(a, p[key].max); }, 0);
    if (max <= 0){ return muted(document.getElementById('chart'), S.empty); }
    const f = frame(pts.length);
    drawAxis(f, max);
    beginTime(f);
    const y = function(v){ return f.y0 - (v / max) * f.plotH; };
    pts.forEach(function(p, i){
      const d = p[key];
      if (!(d.count > 0) && d.max <= 0) return;
      const cx = f.x0 + i*f.bw + f.bw*0.5;
      const bx = f.x0 + i*f.bw + f.bw*0.3;
      const boxW = f.bw*0.4;
      // wick min..max
      f.svg.appendChild(svgEl('line', { class: 'candle-wick', x1: cx, y1: y(d.min).toFixed(1), x2: cx, y2: y(d.max).toFixed(1) }));
      // box avg..p95
      const top = Math.min(y(d.avg), y(d.p95)), bot = Math.max(y(d.avg), y(d.p95));
      const box = svgEl('rect', { class: 'candle-box', x: bx.toFixed(1), y: top.toFixed(1), width: boxW.toFixed(1), height: Math.max(1, bot - top).toFixed(1) });
      f.svg.appendChild(titled(box, bucketText(i)));
      // avg line
      f.svg.appendChild(svgEl('line', { class: 'candle-avg', x1: bx.toFixed(1), y1: y(d.avg).toFixed(1), x2: (bx+boxW).toFixed(1), y2: y(d.avg).toFixed(1) }));
      // p99 tick
      f.svg.appendChild(svgEl('line', { class: 'candle-p99', x1: bx.toFixed(1), y1: y(d.p99).toFixed(1), x2: (bx+boxW).toFixed(1), y2: y(d.p99).toFixed(1) }));
    });
    endTime(f, pts);
    setLegend([
      { color: 'var(--vscode-charts-green, #3fb950)', label: 'avg–p95' },
      { color: 'var(--vscode-descriptionForeground)', label: 'min–max' },
      { color: 'var(--vscode-foreground)', label: 'avg' },
      { color: 'var(--vscode-charts-red, #e5534b)', label: 'p99' },
    ]);
    setExportable(true);
  }

  // "Usage by <dimension>": one horizontal bar per value with tokens, cost and calls, sorted by the chosen metric.
  // Tokens stack the token types; Calls and Cost draw one bar of that metric.
  function drawBreakdown(){
    const chart = document.getElementById('chart');
    const rows = breakdownRows();
    if (rows.length === 0){ return muted(chart, S.empty); }
    const key = splitMetric === 'calls' ? 'calls' : (splitMetric === 'cost' ? 'cost' : 'tokens');
    const max = rows.reduce(function(a, r){ return Math.max(a, r[key] || 0); }, 0) || 1;
    const grid = document.createElement('div'); grid.className = 'brows';
    rows.forEach(function(r){
      const label = document.createElement('div'); label.className = 'brow-label'; label.textContent = r.label; label.title = r.label;
      const track = document.createElement('div'); track.className = 'brow-track';
      const bar = document.createElement('div'); bar.className = 'brow-bar';
      const parts = key === 'tokens' ? [['input', r.input], ['cached', r.cached], ['output', r.output]] : [['single', r[key] || 0]];
      parts.forEach(function(part){
        if (part[1] <= 0) return;
        const s = document.createElement('span'); s.className = part[0];
        s.style.width = ((part[1] / max) * 100).toFixed(2) + '%';
        s.title = r.label + ' \u2014 ' + (part[0] === 'single' ? S.tabs[key] + ': ' + (key === 'cost' ? '$' + part[1].toFixed(4) : part[1]) : S.legend[part[0]] + ': ' + part[1]);
        bar.appendChild(s);
      });
      const text = document.createElement('div'); text.className = 'brow-text'; text.textContent = r.text;
      track.appendChild(bar); track.appendChild(text);
      grid.appendChild(label); grid.appendChild(track);
    });
    chart.appendChild(grid);
    setLegend(key === 'tokens' ? [
      { color: 'var(--vscode-charts-blue, #4c8bf5)', label: S.legend.input },
      { color: 'var(--vscode-charts-yellow, #d7a100)', label: S.legend.cached },
      { color: 'var(--vscode-charts-green, #3fb950)', label: S.legend.output },
    ] : [{ color: 'var(--vscode-charts-blue, #4c8bf5)', label: S.tabs[key] }]);
    setExportable(true);
  }

  // Token heatmap on the shared clock-aligned grid: time runs left to right, each column one local period (labeled
  // along the top) and each row one step within it (labeled on the left); the month is a calendar of half-day
  // columns and week rows. Cells stretch to the panel's width (10-96 pixels); x labels thin so they never collide,
  // each left-justified at the first column it names (a weekday at its AM column); a label that would run past the
  // grid is dropped, never moved. Cells outside the window (after now, or before the
  // month's or year's window) are blank. A cell lists its calls. placeLabels and heatmapSizes are the host's own
  // functions (usageCharts.ts), so the panel and its unit tests share one implementation.
  ${placeLabels.toString()}
  ${heatmapSizes.toString()}
  function drawHeatmap(){
    const chart = document.getElementById('chart');
    const hm = current.heatmap || { cells: [], max: 0, rows: 0, cols: 0 };
    if (!(hm.max > 0)){ return muted(chart, S.empty); }
    const head = document.createElement('strong'); head.textContent = S.heatmapTitle; chart.appendChild(head);
    const cap = document.createElement('div'); cap.className = 'hm-cap'; cap.textContent = hm.caption; chart.appendChild(cap);
    const longest = function(list){ return list.reduce(function(m, l){ return Math.max(m, String(l).length); }, 0); };
    const z = heatmapSizes(chart.clientWidth || 800, hm.cols, longest(hm.rowLabels), longest(hm.colLabels));
    const grid = document.createElement('div'); grid.className = 'heatmap';
    grid.setAttribute('role', 'grid'); grid.setAttribute('aria-label', hm.caption);
    grid.style.gridTemplateColumns = 'auto repeat(' + hm.cols + ', ' + z.colW + 'px)';
    grid.style.gridTemplateRows = 'auto repeat(' + hm.rows + ', ' + z.rowH + 'px)';
    const anchors = hm.anchors && hm.anchors.length ? hm.anchors : [0];
    placeLabels(anchors, hm.cols, z.gap, hm.evenAnchors !== false).forEach(function(col){
      const x = document.createElement('div'); x.className = 'hm-x';
      const text = document.createElement('span'); text.textContent = hm.colLabels[col]; x.appendChild(text);
      x.style.gridRow = '1'; x.style.gridColumn = String(col + 2);
      grid.appendChild(x);
    });
    hm.rowLabels.forEach(function(label, r){
      if (z.rowH < 14 && r % 2 === 1 && r !== hm.rows - 1) return;
      const y = document.createElement('div'); y.className = 'hm-y'; y.textContent = label;
      y.style.gridRow = String(r + 2); y.style.gridColumn = '1';
      grid.appendChild(y);
    });
    hm.cells.forEach(function(c){
      const cell = document.createElement('div');
      cell.style.gridRow = String(c.row + 2); cell.style.gridColumn = String(c.col + 2);
      if (!c.blank){
        cell.className = 'hm l' + c.level + (selectedWindow === c.from ? ' sel' : '');
        cell.tabIndex = 0; cell.setAttribute('role', 'button'); cell.setAttribute('aria-label', c.label); cell.title = c.label;
        cell.addEventListener('click', function(){ openDrillWindow(c.from, c.to, c.label); });
        cell.addEventListener('keydown', function(e){ if (e.key === 'Enter' || e.key === ' '){ e.preventDefault(); openDrillWindow(c.from, c.to, c.label); } });
      }
      grid.appendChild(cell);
    });
    chart.appendChild(grid);
    document.getElementById('hint').textContent = S.heatmapHint;
    const note = document.getElementById('legend');
    note.textContent = '';
    const key = document.createElement('span');
    const none = document.createElement('span'); none.className = 'hm-key';
    const empty = document.createElement('span'); empty.className = 'hm l0'; none.appendChild(empty);
    key.appendChild(none); key.appendChild(document.createTextNode(S.legend.none + ' · ' + S.legend.less));
    const sw = document.createElement('span'); sw.className = 'hm-key';
    [1,2,3,4].forEach(function(l){ const s = document.createElement('span'); s.className = 'hm l' + l; sw.appendChild(s); });
    key.appendChild(sw); key.appendChild(document.createTextNode(S.legend.more + ' · ' + hm.note));
    note.appendChild(key);
    setExportable(true);
  }

  // Drill-down from a heatmap cell: the calls in that cell's window.
  function openDrillWindow(from, to, label){
    selected = -1; selectedWindow = from;
    drillSeq += 1;
    document.getElementById('drill').classList.remove('hidden');
    document.getElementById('drillTitle').textContent = label;
    document.getElementById('drillNote').textContent = S.loadingCalls;
    document.getElementById('drillTable').textContent = '';
    draw();
    vscode.postMessage({ type: 'drill', from: from, to: to, seq: drillSeq });
  }`;
