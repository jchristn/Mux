// i18n gate (I18N.md, docs/I18N.md): every locale has exactly the English keys, with exactly the plural categories
// its language uses (Intl.PluralRules); keeps the same {{placeholders}} and <tags>; has no empty values; every
// statically referenced key exists; no English key is unused. Hard-coded UI literals are caught by the AST rule in
// eslint-rules/i18n-literals.js (`npm run lint`). Runs on Node 22.15+ (type stripping and module.registerHooks).
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { registerHooks } from 'node:module';
import { join, relative } from 'node:path';
import { pathToFileURL } from 'node:url';

// The catalog uses extensionless imports (bundler resolution); teach Node to find `./core` and `./en`.
registerHooks({
  resolve(specifier, context, next) {
    try {
      return next(specifier, context);
    } catch (error) {
      if (!specifier.startsWith('.')) throw error;
      for (const candidate of [specifier + '.ts', specifier + '/index.ts']) {
        try {
          return next(candidate, context);
        } catch {
          // try the next candidate
        }
      }
      throw error;
    }
  },
});

const root = new URL('..', import.meta.url).pathname;
const catalogDir = join(root, 'src/i18n/catalog');
const problems = [];
const PLURAL = /_(zero|one|two|few|many|other)$/;
const EXPECTED = ['es', 'pt', 'fr', 'it', 'de', 'zh', 'ar', 'ru', 'ms', 'hi', 'ja'];

function flatten(tree, prefix = '', out = new Map()) {
  for (const [key, value] of Object.entries(tree)) {
    const full = prefix ? prefix + '.' + key : key;
    if (typeof value === 'string') out.set(full, value);
    else flatten(value, full, out);
  }
  return out;
}

// Placeholders ({{name}} or {{name, format}}) and tags; `skip` leaves one placeholder name out (plural count).
const tokens = (value, skip = '') =>
  [...value.matchAll(/\{\{\s*(\w+)\s*(?:,\s*(\w+)\s*)?\}\}|<\/?(\w+)>/g)]
    .filter((m) => !skip || m[1] !== skip)
    .map((m) => (m[1] ? m[1] + (m[2] ? ':' + m[2] : '') : '<' + m[3] + '>'))
    .sort()
    .join(',');

/** Split a flat catalog into plain keys and plural bases (base -> Map(category -> value)). */
function shape(flat) {
  const plain = new Map();
  const plural = new Map();
  for (const [key, value] of flat) {
    const m = PLURAL.exec(key);
    if (!m) {
      plain.set(key, value);
      continue;
    }
    const base = key.slice(0, -m[0].length);
    if (!plural.has(base)) plural.set(base, new Map());
    plural.get(base).set(m[1], value);
  }
  return { plain, plural };
}

const load = async (path) => import(pathToFileURL(path).href);
const enFlat = flatten((await load(join(catalogDir, 'en/index.ts'))).en);
const en = shape(enFlat);
for (const [base, forms] of en.plural) {
  if (!forms.has('one') || !forms.has('other') || forms.size !== 2)
    problems.push(`en: plural ${base} needs exactly _one and _other`);
  if (en.plain.has(base)) problems.push(`en: ${base} is both a plain key and a plural base`);
}

const localeRoot = join(catalogDir, 'locales');
const localeDirs = (existsSync(localeRoot) ? readdirSync(localeRoot) : []).filter((f) =>
  statSync(join(localeRoot, f)).isDirectory(),
);
for (const code of EXPECTED) if (!localeDirs.includes(code)) problems.push(`missing locale folder locales/${code}/`);

for (const code of localeDirs) {
  const mod = await load(join(catalogDir, 'locales', code, 'index.ts'));
  const catalog = mod[code.replace('-', '_')];
  if (!catalog) {
    problems.push(`locales/${code}/index.ts: no export named ${code}`);
    continue;
  }
  const loc = shape(flatten(catalog));
  for (const [key, english] of en.plain) {
    const value = loc.plain.get(key);
    if (value === undefined) problems.push(`${code}: missing ${key}`);
    else if (!value.trim()) problems.push(`${code}: empty ${key}`);
    else if (tokens(value) !== tokens(english))
      problems.push(`${code}: ${key} placeholders differ (${tokens(value)} vs ${tokens(english)})`);
  }
  for (const key of loc.plain.keys()) if (!en.plain.has(key)) problems.push(`${code}: orphan ${key}`);
  const categories = new Intl.PluralRules(code).resolvedOptions().pluralCategories;
  for (const [base, englishForms] of en.plural) {
    const forms = loc.plural.get(base);
    if (!forms) {
      problems.push(`${code}: missing plural ${base} (${categories.map((c) => '_' + c).join(', ')})`);
      continue;
    }
    for (const category of categories) {
      const value = forms.get(category);
      if (value === undefined) problems.push(`${code}: missing ${base}_${category}`);
      else if (!value.trim()) problems.push(`${code}: empty ${base}_${category}`);
      else if (tokens(value, 'count') !== tokens(englishForms.get('other'), 'count'))
        problems.push(`${code}: ${base}_${category} placeholders differ from English`);
    }
    for (const category of forms.keys())
      if (!categories.includes(category)) problems.push(`${code}: ${base}_${category} is not a ${code} plural form`);
  }
  for (const base of loc.plural.keys()) if (!en.plural.has(base)) problems.push(`${code}: orphan plural ${base}`);
}

// Source scan.
function walk(dir, out = []) {
  for (const name of readdirSync(dir)) {
    const full = join(dir, name);
    if (statSync(full).isDirectory()) walk(full, out);
    else if (/\.(ts|tsx)$/.test(name) && !/\.test\.tsx?$/.test(name) && !full.includes('/i18n/catalog/'))
      out.push(full);
  }
  return out;
}
const sources = walk(join(root, 'src')).map((f) => [f, readFileSync(f, 'utf8')]);
/** Every English key a literal names: the key itself, or every form of a plural base. */
const keysFor = (literal) => {
  if (enFlat.has(literal)) return [literal];
  const forms = en.plural.get(literal);
  return forms ? [...forms.keys()].map((c) => literal + '_' + c) : [];
};
const referenced = new Set();
// Literal keys: t('a.b'), i18nKey="a.b", key: 'a.b' (nav, step, and range tables), and quoted 'a.b' strings.
for (const text of sources.map(([, s]) => s)) {
  for (const m of text.matchAll(/['"`]([a-zA-Z]+(?:\.[a-zA-Z0-9_.]+)+)['"`]/g))
    for (const key of keysFor(m[1])) referenced.add(key);
}
// Keys built at runtime from a prefix: everything under these prefixes counts as referenced.
const dynamicPrefixes = [
  'errors.',
  'explorer.tab',
  'settings.fields.',
  'settings.sections.',
  'settings.values.',
  'settings.fieldErrors.',
];
for (const key of enFlat.keys()) if (dynamicPrefixes.some((p) => key.startsWith(p))) referenced.add(key);
for (const [file, text] of sources) {
  for (const m of text.matchAll(/\bt\(\s*['"]([a-zA-Z]+(?:\.[a-zA-Z0-9_]+)+)['"]/g)) {
    if (!keysFor(m[1]).length) problems.push(`${relative(root, file)}: unknown key ${m[1]}`);
  }
  for (const m of text.matchAll(/i18nKey=["']([^"']+)["']/g))
    if (!keysFor(m[1]).length) problems.push(`${relative(root, file)}: unknown key ${m[1]}`);
}
for (const key of enFlat.keys())
  if (!referenced.has(key)) problems.push(`orphan English key ${key} (not referenced in src)`);

if (problems.length) {
  console.error(problems.join('\n'));
  console.error(`\n${problems.length} i18n problem(s).`);
  process.exit(1);
}
console.log(`i18n OK: ${enFlat.size} keys (${en.plural.size} plural), ${localeDirs.length} translated locales.`);
