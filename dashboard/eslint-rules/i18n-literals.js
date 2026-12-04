// AST lint for hard-coded UI text (I18N.md "CI checks"; docs/I18N.md "Hard-coded text"). Every string a person reads
// comes from the catalog through t(). The rule reports, in .tsx files:
// - JSX text with two or more letters;
// - string literals and template text in JSX children and in user-facing attributes (title, aria-label, placeholder,
//   alt, label, and component props such as pageTitle, addLabel, subtitle);
// - string literals assigned to user-facing object properties (header, label, title, placeholder, tooltip, message).
// Allowed: brand names and technical tokens that read the same in every language (ALLOWED), and values without a
// space that look technical (paths, ids, code: anything with . / _ : # { } = or digits only).
const ALLOWED = new Set(['Mux', 'Mux Cloud', 'mux', 'GitHub', 'curl', 'fetch', 'C#', 'JSON', 'OK', 'TOTP']);
const ATTRIBUTE =
  /^(title|alt|placeholder|label|aria-label|aria-description|aria-placeholder|aria-valuetext|caption|subtitle|pageTitle|addLabel|body|message|header|tooltip|confirmLabel|[a-z]+Label|[a-z]+Title)$/;
const PROPERTY = /^(header|label|title|placeholder|tooltip|message|subtitle|description)$/;
const LETTERS = /\p{L}{2,}/u;

function isUserText(value) {
  const text = value.trim();
  if (!text || !LETTERS.test(text) || ALLOWED.has(text)) return false;
  if (!/\s/.test(text) && /[./_:#{}=]|^[A-Z0-9-]+$/.test(text)) return false;
  return true;
}

function templateText(node) {
  return node.quasis.map((q) => q.value.cooked ?? '').join(' ');
}

/** @type {import('eslint').Rule.RuleModule} */
const noLiteralString = {
  meta: {
    type: 'problem',
    docs: { description: 'Disallow hard-coded user-facing text; use t() and the catalog.' },
    schema: [],
    messages: { literal: 'Hard-coded UI text "{{text}}": add a catalog key and use t().' },
  },
  create(context) {
    if (!context.filename.endsWith('.tsx')) return {};
    const report = (node, text) =>
      context.report({ node, messageId: 'literal', data: { text: text.trim().slice(0, 40) } });
    const literalText = (node) => {
      if (!node) return null;
      if (node.type === 'Literal' && typeof node.value === 'string') return node.value;
      if (node.type === 'TemplateLiteral') return templateText(node);
      return null;
    };
    return {
      JSXText(node) {
        if (isUserText(node.value)) report(node, node.value);
      },
      JSXAttribute(node) {
        const name = node.name.type === 'JSXIdentifier' ? node.name.name : null;
        if (!name || !ATTRIBUTE.test(name) || !node.value) return;
        const value =
          node.value.type === 'JSXExpressionContainer' ? literalText(node.value.expression) : literalText(node.value);
        if (value !== null && isUserText(value)) report(node.value, value);
      },
      JSXExpressionContainer(node) {
        if (node.parent.type !== 'JSXElement' && node.parent.type !== 'JSXFragment') return;
        const value = literalText(node.expression);
        if (value !== null && isUserText(value)) report(node, value);
      },
      Property(node) {
        const key = node.key.type === 'Identifier' ? node.key.name : null;
        if (!key || !PROPERTY.test(key)) return;
        const value = literalText(node.value);
        if (value !== null && isUserText(value)) report(node.value, value);
      },
    };
  },
};

export default { rules: { 'no-literal-string': noLiteralString } };
