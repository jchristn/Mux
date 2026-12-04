// Generate the VS Code extension's string files from the one catalog source (docs/I18N.md).
//
//   node tools/i18n/gen.js           write the generated files
//   node tools/i18n/gen.js --check   write nothing; exit 1 and name each file that differs from what this script
//                                    produces (a hand edit, or a catalog change that was not regenerated)
//
// Source: src/Mux.Localization/Catalog/<locale>/vscode-manifest.json (keys "vscode.manifest.<nls key>") and
// vscode-runtime.json (keys "vscode.<name>", whose English value is the message the TypeScript passes to
// vscode.l10n.t; VS Code keys its runtime bundles by that English text, the platform exception in docs/I18N.md).
//
// Output, under src/Mux.VSCode:
//   package.nls.json and package.nls.<locale>.json   manifest strings; a key a locale lacks gets English
//   l10n/bundle.l10n.<locale>.json                    runtime strings, English text to translation; a key a locale
//                                                     lacks is left out, so VS Code shows the English text
//   qps-ploc for both, generated from English with the same expansion the C# catalog uses (PseudoLocalizer.cs)
//
// The C# surfaces (TUI, CLI, desktop, server) read the same catalog at run time: Mux.Localization embeds every
// other catalog file, so they need no generated copy. Needs only node, no packages.
'use strict';
const fs = require('fs');
const path = require('path');

const LOCALES = ['es', 'pt', 'fr', 'it', 'de', 'zh', 'ar', 'ru', 'ms', 'hi', 'ja'];
const PSEUDO = 'qps-ploc';
const root = path.join(__dirname, '..', '..');
const catalogDir = path.join(root, 'src', 'Mux.Localization', 'Catalog');
const extensionDir = path.join(root, 'src', 'Mux.VSCode');

const args = process.argv.slice(2);
const checkMode = args.includes('--check');
if (args.some((a) => a !== '--check')) {
  console.error('usage: node tools/i18n/gen.js [--check]');
  process.exit(2);
}

const PLAIN = 'abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ';
const ACCENTED = 'ȧƀƈḓḗƒɠħīĵķŀḿƞǿƥɋřşŧŭṽẇẋẏẑȦƁƇḒḖƑƓĦĪĴĶĿḾȠǾƤɊŘŞŦŬṼẆẊẎẐ';

// The qps-ploc form: accented letters outside {placeholders}, bracketed, padded about 35 percent.
function expand(value) {
  let out = '[';
  for (let i = 0; i < value.length;) {
    const c = value[i];
    if (c === '{' || c === '}') {
      if (value[i + 1] === c) { out += c + c; i += 2; continue; }
      const close = c === '{' ? value.indexOf('}', i + 1) : -1;
      const end = close < 0 ? i + 1 : close + 1;
      out += value.slice(i, end);
      i = end;
      continue;
    }
    const index = PLAIN.indexOf(c);
    out += index >= 0 ? ACCENTED[index] : c;
    i++;
  }
  return out + ' ' + '~'.repeat(Math.max(1, Math.round(value.length * 0.35))) + ']';
}

function readArea(locale, area) {
  const file = path.join(catalogDir, locale, area + '.json');
  if (!fs.existsSync(file)) return {};
  return JSON.parse(fs.readFileSync(file, 'utf8'));
}

function json(value) {
  return JSON.stringify(value, null, 2) + '\n';
}

// Every generated file: [{ rel, text }].
function build() {
  const files = [];
  const manifestPrefix = 'vscode.manifest.';
  const enManifest = readArea('en', 'vscode-manifest');
  const enRuntime = readArea('en', 'vscode-runtime');

  const nls = (map) => {
    const out = {};
    for (const key of Object.keys(enManifest)) {
      out[key.slice(manifestPrefix.length)] = map[key] !== undefined ? map[key] : enManifest[key];
    }
    return out;
  };
  const bundle = (map) => {
    const out = {};
    for (const key of Object.keys(enRuntime)) {
      if (map[key] !== undefined) out[enRuntime[key]] = map[key];
    }
    return out;
  };

  files.push({ rel: 'package.nls.json', text: json(nls(enManifest)) });
  for (const locale of LOCALES) {
    files.push({ rel: `package.nls.${locale}.json`, text: json(nls(readArea(locale, 'vscode-manifest'))) });
    files.push({ rel: path.join('l10n', `bundle.l10n.${locale}.json`), text: json(bundle(readArea(locale, 'vscode-runtime'))) });
  }

  const pseudoManifest = {};
  for (const [key, value] of Object.entries(enManifest)) pseudoManifest[key] = expand(value);
  const pseudoRuntime = {};
  for (const [key, value] of Object.entries(enRuntime)) pseudoRuntime[key] = expand(value);
  files.push({ rel: `package.nls.${PSEUDO}.json`, text: json(nls(pseudoManifest)) });
  files.push({ rel: path.join('l10n', `bundle.l10n.${PSEUDO}.json`), text: json(bundle(pseudoRuntime)) });
  return files;
}

const stale = [];
for (const file of build()) {
  const target = path.join(extensionDir, file.rel);
  // Compare without line endings: a Windows checkout can hold CRLF copies of the LF files this script writes.
  const current = fs.existsSync(target) ? fs.readFileSync(target, 'utf8').replace(/\r\n/g, '\n') : null;
  if (current === file.text) continue;
  if (checkMode) {
    stale.push(file.rel.split(path.sep).join('/'));
  } else {
    fs.mkdirSync(path.dirname(target), { recursive: true });
    fs.writeFileSync(target, file.text, 'utf8');
  }
}

if (checkMode && stale.length > 0) {
  console.error('i18n: generated files are out of date; run node tools/i18n/gen.js:');
  for (const rel of stale) console.error('  src/Mux.VSCode/' + rel);
  process.exit(1);
}
if (!checkMode) console.error('i18n: VS Code string files generated from src/Mux.Localization/Catalog.');
