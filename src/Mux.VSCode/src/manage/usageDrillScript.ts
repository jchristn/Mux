/**
 * The last part of the usage webview's script: the failure reasons list, the drill-down table of one bucket's calls,
 * and the handler for the data the extension host posts. Joined into the page by usageHtml.ts.
 */
export const USAGE_DRILL_SCRIPT = `  // Failure reasons for the Calls tab: error codes with counts and shares, most frequent first.
  function renderFailures(){
    const aside = document.getElementById('aside');
    const h = document.createElement('h2'); h.textContent = S.failureReasons; aside.appendChild(h);
    const items = current.failures || [];
    if (items.length === 0){ const d = document.createElement('div'); d.className = 'hint'; d.textContent = S.noFailures; aside.appendChild(d); return; }
    const ul = document.createElement('ul'); ul.className = 'reasons';
    items.forEach(function(f){
      const li = document.createElement('li');
      const code = document.createElement('code'); code.textContent = f.code;
      const count = document.createElement('span'); count.textContent = f.count + ' (' + f.share + ')';
      li.appendChild(code); li.appendChild(count); ul.appendChild(li);
    });
    aside.appendChild(ul);
  }

  // Drill-down: ask the host for the calls in bucket i's window and show a loading table until they arrive.
  function openDrill(i){
    const p = current && current.series[i];
    if (!p) return;
    selected = i; selectedWindow = null; moveCursor();
    drillSeq += 1;
    document.getElementById('drill').classList.remove('hidden');
    document.getElementById('drillTitle').textContent = p.label;
    document.getElementById('drillNote').textContent = S.loadingCalls;
    document.getElementById('drillTable').textContent = '';
    vscode.postMessage({ type: 'drill', from: p.from, to: p.to, seq: drillSeq });
  }

  function closeDrill(){
    const fromHeatmap = selectedWindow !== null;
    selected = -1; selectedWindow = null; drillSeq += 1;
    if (fromHeatmap) draw();
    document.getElementById('drill').classList.add('hidden');
    moveCursor();
    if (plot) plot.svg.focus();
  }
  document.getElementById('drillClose').addEventListener('click', closeDrill);
  document.addEventListener('keydown', function(e){ if (e.key === 'Escape' && (selected >= 0 || selectedWindow !== null)) closeDrill(); });

  function renderDrill(d){
    if (d.seq !== drillSeq) return;
    document.getElementById('drillTitle').textContent = d.title;
    document.getElementById('drillNote').textContent = d.note;
    const table = document.getElementById('drillTable'); table.textContent = '';
    if (!d.rows.length) return;
    const head = document.createElement('tr');
    S.columns.forEach(function(c, i){ const th = document.createElement('th'); th.textContent = c; if (i === 3 || i === 4) th.className = 'num'; head.appendChild(th); });
    table.appendChild(head);
    d.rows.forEach(function(r){
      const tr = document.createElement('tr');
      [r.time, r.model, r.endpoint, r.tokens, r.latency, r.status].forEach(function(v, i){
        const td = document.createElement('td'); td.textContent = v;
        if (i === 3 || i === 4) td.className = 'num';
        if (i === 5 && r.failed) td.className = 'fail';
        tr.appendChild(td);
      });
      table.appendChild(tr);
    });
  }

  window.addEventListener('message', function(e){
    const msg = e.data || {};
    if (msg.type === 'drill') return renderDrill(msg);
    current = msg; range = current.range || range; syncActive(rangesEl, 'range', range);
    endpoint = current.endpoint || ''; model = current.model || ''; dimension = current.dimension || dimension;
    splitMetric = current.splitMetric || splitMetric; mode = current.mode || mode;
    dimensionEl.value = dimension; splitMetricEl.value = splitMetric; syncMode(); labelTabs();
    fillSelect(endpointEl, S.filters.allEndpoints, current.endpoints, endpoint);
    fillSelect(modelEl, S.filters.allModels, current.models, model);
    renderKpis(current.kpis || []);
    renderPricing(current.pricing || null);
    // New data means new buckets, so a drill-down from the previous load no longer applies.
    cursor = -1;
    if (selected >= 0 || selectedWindow !== null){ selected = -1; selectedWindow = null; drillSeq += 1; document.getElementById('drill').classList.add('hidden'); }
    draw();
  });`;
