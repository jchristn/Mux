/**
 * The part of the usage webview's script behind Save PNG: it redraws the chart as a standalone SVG and rasterizes it.
 * Joined into the page by usageHtml.ts.
 */
export const USAGE_CAPTURE_SCRIPT = `  // Save PNG: redraws the chart and its legend as one standalone SVG (every box, text run and the chart's own SVG at
  // their on-screen positions, with the theme's computed colors written in, since the image cannot see the webview's
  // CSS variables), draws it onto a canvas at 2x and hands back a PNG data: URL.
  function captureSvg(root, title){
    const box = root.getBoundingClientRect();
    const head = title ? 30 : 0;
    const pad = 12, W = Math.ceil(box.width) + 2 * pad, H = Math.ceil(box.height) + head + pad;
    const out = document.createElementNS(NS, 'svg');
    function add(name, attrs, parent){ const e = document.createElementNS(NS, name); for (const k in attrs) e.setAttribute(k, attrs[k]); (parent || out).appendChild(e); return e; }
    out.setAttribute('xmlns', NS); out.setAttribute('width', String(W)); out.setAttribute('height', String(H)); out.setAttribute('viewBox', '0 0 ' + W + ' ' + H);
    function solid(c){ return !!c && c !== 'transparent' && !(c.indexOf('rgba(') === 0 && parseFloat(c.slice(c.lastIndexOf(',') + 1)) === 0); }
    const page = getComputedStyle(document.body), html = getComputedStyle(document.documentElement);
    add('rect', { x: 0, y: 0, width: W, height: H, fill: solid(page.backgroundColor) ? page.backgroundColor : (solid(html.backgroundColor) ? html.backgroundColor : '#ffffff') });
    if (title){ const t = add('text', { x: pad, y: 20, fill: page.color, 'font-family': page.fontFamily, 'font-size': 14, 'font-weight': 600 }); t.textContent = title; }
    const dx = pad - box.left, dy = head - box.top;
    function shown(cs){ return cs.display !== 'none' && cs.visibility !== 'hidden' && parseFloat(cs.opacity) !== 0; }
    function text(node, cs){
      const str = node.textContent.trim(); if (!str) return;
      const range = document.createRange(); range.selectNodeContents(node);
      const r = range.getBoundingClientRect(); if (!(r.width > 0)) return;
      const t = add('text', { x: (r.left + dx).toFixed(1), y: (r.top + dy + r.height / 2).toFixed(1), 'dominant-baseline': 'central', fill: cs.color, 'font-family': cs.fontFamily, 'font-size': cs.fontSize, 'font-weight': cs.fontWeight });
      t.textContent = str;
    }
    const PROPS = ['fill', 'stroke', 'stroke-width', 'stroke-opacity', 'fill-opacity', 'opacity', 'visibility', 'font-size', 'font-family', 'font-weight', 'text-anchor', 'dominant-baseline', 'vector-effect', 'stroke-linecap', 'stroke-linejoin'];
    function embed(svg, r){
      const copy = svg.cloneNode(true);
      const src = [svg].concat(Array.prototype.slice.call(svg.querySelectorAll('*')));
      const dst = [copy].concat(Array.prototype.slice.call(copy.querySelectorAll('*')));
      src.forEach(function(e, i){
        const cs = getComputedStyle(e), d = dst[i];
        PROPS.forEach(function(p){ const v = cs.getPropertyValue(p); if (v) d.setAttribute(p, v); });
        d.removeAttribute('class');
        if (cs.display === 'none' || e.tagName === 'title') d.setAttribute('display', 'none');
      });
      copy.removeAttribute('tabindex'); copy.removeAttribute('style');
      copy.setAttribute('x', (r.left + dx).toFixed(1)); copy.setAttribute('y', (r.top + dy).toFixed(1));
      copy.setAttribute('width', r.width.toFixed(1)); copy.setAttribute('height', r.height.toFixed(1));
      out.appendChild(copy);
    }
    function walk(el){
      const cs = getComputedStyle(el); if (!shown(cs)) return;
      const r = el.getBoundingClientRect();
      if (el.tagName.toLowerCase() === 'svg'){ if (r.width > 0) embed(el, r); return; }
      if (r.width > 0 && r.height > 0){
        if (solid(cs.backgroundColor)) add('rect', { x: (r.left + dx).toFixed(1), y: (r.top + dy).toFixed(1), width: r.width.toFixed(1), height: r.height.toFixed(1), rx: parseFloat(cs.borderTopLeftRadius) || 0, fill: cs.backgroundColor });
        [['Top', 0, 0, r.width, 0], ['Bottom', 0, r.height, r.width, r.height], ['Left', 0, 0, 0, r.height], ['Right', r.width, 0, r.width, r.height]].forEach(function(b){
          const w = parseFloat(cs['border' + b[0] + 'Width']) || 0;
          if (w > 0 && cs['border' + b[0] + 'Style'] !== 'none' && solid(cs['border' + b[0] + 'Color'])) add('line', { x1: (r.left + dx + b[1]).toFixed(1), y1: (r.top + dy + b[2]).toFixed(1), x2: (r.left + dx + b[3]).toFixed(1), y2: (r.top + dy + b[4]).toFixed(1), stroke: cs['border' + b[0] + 'Color'], 'stroke-width': w });
        });
      }
      Array.prototype.forEach.call(el.childNodes, function(c){ if (c.nodeType === 3) text(c, cs); else if (c.nodeType === 1) walk(c); });
    }
    walk(root);
    return { svg: out, width: W, height: H };
  }
  function rasterize(cap, done){
    const xml = new XMLSerializer().serializeToString(cap.svg);
    const img = new Image();
    img.onload = function(){
      const canvas = document.createElement('canvas');
      canvas.width = cap.width * 2; canvas.height = cap.height * 2;
      const g = canvas.getContext('2d'); g.scale(2, 2); g.drawImage(img, 0, 0, cap.width, cap.height);
      try { done(canvas.toDataURL('image/png')); } catch (e) { done(null); }
    };
    img.onerror = function(){ done(null); };
    img.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(xml);
  }
  function chartPng(done){
    const tab = metricsEl.querySelector('[data-metric="' + metric + '"]');
    const title = 'mux · ' + (tab ? tab.textContent : metric) + ' · ' + (S.ranges[range] || range);
    rasterize(captureSvg(document.getElementById('capture'), title), done);
  }`;
