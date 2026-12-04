import { RuleTester } from 'eslint';
import tseslint from 'typescript-eslint';
import { describe, it } from 'vitest';
import plugin from './i18n-literals.js';

RuleTester.describe = describe;
RuleTester.it = it;

const tester = new RuleTester({
  languageOptions: { parser: tseslint.parser, parserOptions: { ecmaFeatures: { jsx: true } } },
});

tester.run('no-literal-string', plugin.rules['no-literal-string'], {
  valid: [
    { filename: 'a.tsx', code: 'const a = <p>{t("machines.title")}</p>;' },
    { filename: 'a.tsx', code: 'const a = <code>/v3.0/api/machines</code>;' },
    { filename: 'a.tsx', code: 'const a = <span>Mux Cloud</span>;' },
    { filename: 'a.tsx', code: 'const a = <input placeholder={EXAMPLE} className="input mono" />;' },
    { filename: 'a.ts', code: 'const columns = [{ header: "Name" }];' },
  ],
  invalid: [
    { filename: 'a.tsx', code: 'const a = <p>Machines</p>;', errors: 1 },
    { filename: 'a.tsx', code: 'const a = <button title="Close menu" />;', errors: 1 },
    { filename: 'a.tsx', code: 'const a = <button aria-label={"Close menu"} />;', errors: 1 },
    { filename: 'a.tsx', code: 'const a = <p>{`Hello there`}</p>;', errors: 1 },
    { filename: 'a.tsx', code: 'const columns = [{ header: "Name" }];', errors: 1 },
  ],
});
