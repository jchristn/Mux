// Records the mocked API for the Playwright tests from a live mux server: every parameterless GET route in its
// OpenAPI document, plus the first record of each list. Paths that name this machine (the config folder, the home
// folder) are replaced with neutral ones. Usage:
//   node tests/e2e/fixtures/capture.mjs http://127.0.0.1:8710 <api key>
// writes tests/e2e/fixtures/api.json. Review the diff before committing it.
import { writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { fileURLToPath } from 'node:url';

const [, , base = 'http://127.0.0.1:8710', key = ''] = process.argv;
const headers = { Authorization: 'Bearer ' + key };
const SKIP = [/\/stream$/, /\/export$/, /\/openapi/, /\/ws-tickets$/, /\/bootstrap-codes$/, /\/restart$/];

async function get(path) {
  const res = await fetch(base + path, { headers });
  const text = await res.text();
  if (!(res.headers.get('content-type') ?? '').includes('json')) return null;
  return { status: res.status, body: text ? JSON.parse(text) : null };
}

const doc = (await get('/openapi.json')).body;
const out = { capturedUtc: new Date().toISOString(), routes: {} };
for (const [path, item] of Object.entries(doc.paths)) {
  if (!item.get || path.includes('{') || SKIP.some((re) => re.test(path))) continue;
  if (!path.startsWith('/v3.0/api/')) continue;
  const reply = await get(path);
  if (!reply) continue;
  out.routes[path] = reply;
  const first = reply.body && Array.isArray(reply.body.items) ? reply.body.items[0] : null;
  const detail = Object.keys(doc.paths).find((p) => p.startsWith(path + '/{') && p.split('/').length === path.split('/').length + 1);
  if (first && detail && doc.paths[detail].get) {
    const id = first.id ?? first.name ?? first.key ?? first.modelId;
    if (id !== undefined) {
      const one = await get(path + '/' + encodeURIComponent(id));
      if (one) out.routes[path + '/' + encodeURIComponent(id)] = one;
    }
  }
}
out.routes['/openapi.json'] = { status: 200, body: doc };

let text = JSON.stringify(out, null, 1);
const config = (await get('/v3.0/api/overview')).body?.configDir;
if (config) text = text.split(JSON.stringify(config).slice(1, -1)).join('/home/dev/.mux');
text = text.split(JSON.stringify(homedir()).slice(1, -1)).join('/home/dev');
text = text.split(key).join('mux_********');
// Repository guardrails (scripts/check-source.sh): loopback by address, and no em-dash characters.
text = text.replace(/localhost/g, '127.0.0.1').replace(/\u2014/g, ', '); // check-source: allow-localhost (rewrites it)
writeFileSync(fileURLToPath(new URL('./api.json', import.meta.url)), text + '\n');
console.log('captured ' + Object.keys(out.routes).length + ' routes');
