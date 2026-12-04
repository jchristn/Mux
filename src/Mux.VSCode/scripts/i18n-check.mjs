// The extension's i18n gate (docs/I18N.md, "Checks"). Fails when:
//   - the generated package.nls.*.json or l10n/bundle.l10n.*.json files differ from the catalog source
//     (tools/i18n/gen.js --check);
//   - the manifest references a %key% the English manifest strings lack, or an English manifest string is never
//     referenced (orphan);
//   - the TypeScript passes vscode.l10n.t a message the catalog lacks (missing), or the catalog has a runtime message
//     nothing passes (orphan);
//   - a translated locale lacks a key English has, or has one English does not;
//   - a file has more hard-coded user-facing literals (message boxes, quick picks, input boxes, tree items) than
//     scripts/i18n-literal-baseline.json allows. The baseline may only fall: lower it when you remove literals.
// Run: npm run i18n (needs npm ci for the TypeScript compiler API).

import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { scanSources } from './i18n-source.mjs';

const here = dirname(fileURLToPath(import.meta.url));
const root = join(here, '..');
const repo = join(root, '..', '..');
const catalog = join(repo, 'src', 'Mux.Localization', 'Catalog');
const locales = ['es', 'pt', 'fr', 'it', 'de', 'zh', 'ar', 'ru', 'ms', 'hi', 'ja'];
const problems = [];

try {
    execFileSync(process.execPath, [join(repo, 'tools', 'i18n', 'gen.js'), '--check'], { stdio: 'pipe' });
} catch (error) {
    problems.push(String(error.stderr || error.message).trim());
}

const readArea = (locale, area) => {
    const file = join(catalog, locale, area + '.json');
    return existsSync(file) ? JSON.parse(readFileSync(file, 'utf8')) : {};
};

const manifest = readFileSync(join(root, 'package.json'), 'utf8');
const english = JSON.parse(readFileSync(join(root, 'package.nls.json'), 'utf8'));
const referenced = new Set([...manifest.matchAll(/%([A-Za-z0-9_.]+)%/g)].map((m) => m[1]));
for (const key of referenced) {
    if (!(key in english)) problems.push(`Manifest references %${key}% but the catalog has no vscode.manifest.${key}.`);
}
for (const key of Object.keys(english)) {
    if (!referenced.has(key)) problems.push(`vscode.manifest.${key} is never referenced by package.json (orphan).`);
}

const { usedMessages, literals } = scanSources(root);
const runtime = readArea('en', 'vscode-runtime');
const catalogMessages = new Set(Object.values(runtime));
for (const [message, where] of usedMessages) {
    if (!catalogMessages.has(message)) {
        problems.push(`l10n.t(${JSON.stringify(message)}) at ${where[0]} is not in Catalog/en/vscode-runtime.json.`);
    }
}
for (const [key, message] of Object.entries(runtime)) {
    if (!usedMessages.has(message)) problems.push(`${key} is never passed to vscode.l10n.t (orphan).`);
}

for (const area of ['vscode-manifest', 'vscode-runtime']) {
    const englishKeys = Object.keys(readArea('en', area));
    for (const locale of locales) {
        const localeMap = readArea(locale, area);
        for (const key of englishKeys) {
            if (!(key in localeMap)) problems.push(`Locale ${locale} is missing ${key} (${area}).`);
        }
        for (const key of Object.keys(localeMap)) {
            if (!englishKeys.includes(key)) problems.push(`Locale ${locale} has ${key}, which English does not (${area}).`);
        }
    }
}

const baseline = JSON.parse(readFileSync(join(here, 'i18n-literal-baseline.json'), 'utf8'));
const counts = {};
for (const literal of literals) counts[literal.file] = (counts[literal.file] ?? 0) + 1;
for (const [file, count] of Object.entries(counts)) {
    const allowed = baseline[file] ?? 0;
    if (count > allowed) {
        const found = literals.filter((l) => l.file === file).map((l) => `${l.line}: ${JSON.stringify(l.text)}`).join('; ');
        problems.push(`${file} has ${count} hard-coded user-facing literal(s), baseline ${allowed}; wrap new text in vscode.l10n.t (${found}).`);
    }
}

if (problems.length > 0) {
    for (const problem of problems) console.error(`i18n: ${problem}`);
    process.exit(1);
}

console.error(`i18n check passed: ${Object.keys(english).length} manifest keys, ${usedMessages.size} runtime messages, ${locales.length} locales.`);
