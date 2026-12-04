// Serves dashboard/dist the way Mux.Server's DashboardAssets does, for Playwright: `/` redirects to /dashboard/, the
// application page gets the base path and `<base href>`, assets under /dashboard/ are files, other paths under
// /dashboard/ fall back to the page, and unknown files are 404. API calls are mocked by the tests (page.route), so
// anything under /v3.0 answers 404 here. Usage: node scripts/serve-dist.mjs [port] (default 4174).
import { createServer } from 'node:http';
import { existsSync, readFileSync, statSync } from 'node:fs';
import { extname, join, normalize } from 'node:path';
import { fileURLToPath } from 'node:url';

const dist = fileURLToPath(new URL('../dist/', import.meta.url));
const port = Number(process.argv[2] ?? 4174);
const TYPES = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.png': 'image/png',
  '.svg': 'image/svg+xml',
  '.woff2': 'font/woff2',
};

function page() {
  const html = readFileSync(join(dist, 'index.html'), 'utf8');
  return html.replace('<head>', '<head>\n    <base href="/dashboard/" />');
}

createServer((req, res) => {
  const path = decodeURIComponent(new URL(req.url ?? '/', 'http://127.0.0.1').pathname);
  if (path === '/') {
    res.writeHead(302, { Location: '/dashboard/' }).end();
    return;
  }
  if (path !== '/dashboard' && !path.startsWith('/dashboard/')) {
    res.writeHead(404, { 'Content-Type': 'application/json' }).end('{"code":"NotFound","message":"Not mocked."}');
    return;
  }
  const rel = normalize(path.slice('/dashboard'.length)).replace(/^[/\\]+/, '');
  const file = join(dist, rel);
  if (rel && !rel.includes('..') && existsSync(file) && statSync(file).isFile()) {
    res.writeHead(200, { 'Content-Type': TYPES[extname(file)] ?? 'application/octet-stream' });
    res.end(readFileSync(file));
    return;
  }
  const last = rel.split('/').pop() ?? '';
  if (last.includes('.') || rel.startsWith('assets/')) {
    res.writeHead(404).end();
    return;
  }
  res.writeHead(200, { 'Content-Type': TYPES['.html'], 'Cache-Control': 'no-store' }).end(page());
}).listen(port, '127.0.0.1', () => console.log('serve-dist: http://127.0.0.1:' + port + '/dashboard/'));
