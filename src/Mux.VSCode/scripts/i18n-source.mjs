// Reads the extension's TypeScript with the TypeScript compiler API and reports, for the i18n checks:
//   - usedMessages: every literal message passed to vscode.l10n.t (string, no-substitution template, or { message })
//   - literals: user-facing string literals that bypass l10n.t (message boxes, quick picks, input boxes, tree items,
//     status bar items, and webview panel titles), as { file, line, text }
// Shared by scripts/i18n-check.mjs. Needs the "typescript" dev dependency (npm ci).

import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';
import ts from 'typescript';

// Calls whose string arguments a user reads.
const MESSAGE_CALLS = new Set([
    'showInformationMessage', 'showWarningMessage', 'showErrorMessage', 'setStatusBarMessage',
    'createWebviewPanel', 'withProgress',
]);

// Object properties a user reads (quick pick items, input boxes, tree items, status bar items, progress).
const MESSAGE_PROPERTIES = new Set([
    'title', 'placeHolder', 'placeholder', 'prompt', 'label', 'description', 'detail', 'tooltip', 'validationMessage',
]);

function walkFiles(dir, out) {
    for (const name of readdirSync(dir)) {
        const path = join(dir, name);
        if (statSync(path).isDirectory()) {
            walkFiles(path, out);
        } else if (name.endsWith('.ts') && !name.endsWith('.d.ts')) {
            out.push(path);
        }
    }
    return out;
}

function isL10nCall(node) {
    return ts.isCallExpression(node)
        && ts.isPropertyAccessExpression(node.expression)
        && node.expression.name.text === 't'
        && ts.isPropertyAccessExpression(node.expression.expression)
        && node.expression.expression.name.text === 'l10n';
}

function literalText(node) {
    if (ts.isStringLiteral(node) || ts.isNoSubstitutionTemplateLiteral(node)) {
        return node.text;
    }
    if (ts.isParenthesizedExpression(node)) {
        return literalText(node.expression);
    }
    if (ts.isBinaryExpression(node) && node.operatorToken.kind === ts.SyntaxKind.PlusToken) {
        const left = literalText(node.left);
        const right = literalText(node.right);
        return left !== null && right !== null ? left + right : null;
    }
    return null;
}

function looksLikeWords(text) {
    // At least two letters in a row and a space, or a capitalized word: identifiers, ids, and codicons are skipped.
    if (/^\$\([a-z-]+\)$/.test(text)) {
        return false;
    }
    return /[A-Za-z]{2,}/.test(text) && (/\s/.test(text.trim()) || /^[A-Z][a-z]/.test(text));
}

/**
 * Scan the extension sources.
 * @param {string} root The extension folder (src/Mux.VSCode).
 * @returns {{ usedMessages: Map<string, string[]>, literals: { file: string, line: number, text: string }[] }}
 */
export function scanSources(root) {
    const usedMessages = new Map();
    const literals = [];
    for (const file of walkFiles(join(root, 'src'), [])) {
        const rel = relative(root, file).split('\\').join('/');
        const text = readFileSync(file, 'utf8');
        const source = ts.createSourceFile(file, text, ts.ScriptTarget.Latest, true);
        const lineOf = (node) => source.getLineAndCharacterOfPosition(node.getStart(source)).line + 1;
        const report = (node) => {
            const value = literalText(node);
            if (value !== null && looksLikeWords(value)) {
                literals.push({ file: rel, line: lineOf(node), text: value });
            }
        };

        const visit = (node) => {
            if (isL10nCall(node) && node.arguments.length > 0) {
                const first = node.arguments[0];
                let message = literalText(first);
                if (message === null && ts.isObjectLiteralExpression(first)) {
                    for (const property of first.properties) {
                        if (ts.isPropertyAssignment(property) && property.name.getText(source) === 'message') {
                            message = literalText(property.initializer);
                        }
                    }
                }
                if (message !== null) {
                    const where = usedMessages.get(message) ?? [];
                    where.push(rel + ':' + lineOf(node));
                    usedMessages.set(message, where);
                }
                return;
            }

            if (ts.isCallExpression(node)) {
                const callee = node.expression;
                const name = ts.isPropertyAccessExpression(callee) ? callee.name.text : ts.isIdentifier(callee) ? callee.text : '';
                if (MESSAGE_CALLS.has(name)) {
                    for (const argument of node.arguments) {
                        report(argument);
                    }
                }
            }

            if (ts.isPropertyAssignment(node) && MESSAGE_PROPERTIES.has(node.name.getText(source).replace(/['"]/g, ''))) {
                report(node.initializer);
            }

            if (ts.isNewExpression(node) && ts.isPropertyAccessExpression(node.expression)
                && node.expression.name.text === 'TreeItem' && node.arguments && node.arguments.length > 0) {
                report(node.arguments[0]);
            }

            if (ts.isBinaryExpression(node) && node.operatorToken.kind === ts.SyntaxKind.EqualsToken
                && ts.isPropertyAccessExpression(node.left) && MESSAGE_PROPERTIES.has(node.left.name.text)) {
                report(node.right);
            }

            ts.forEachChild(node, visit);
        };

        visit(source);
    }

    return { usedMessages, literals };
}
