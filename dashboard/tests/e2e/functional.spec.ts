import { expect, test, type Page } from '@playwright/test';
import { fixture, mockServer, now } from './mock';
import { PAGES, at } from './routes';

// Functional checks against the mocked server: sign-in, every page renders without errors or unmocked calls, the
// shell's chips, and the Endpoints create flow (PATCH-free create, If-Match edit).

function watchErrors(page: Page): string[] {
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(String(e)));
  page.on('console', (m) => {
    if (m.type() === 'error' && !m.text().includes('Failed to load resource')) errors.push(m.text());
  });
  return errors;
}

test.beforeEach(async ({ page }) => {
  await page.clock.setFixedTime(now);
});

test('offers the setup wizard on first run and records a skip', async ({ page }) => {
  const fields = fixture('/v3.0/api/settings/fields')!.body as { fields: { path: string; value: unknown }[] };
  const firstRun = {
    ...fields,
    fields: fields.fields.map((f) => (f.path === 'setupCompleted' ? { ...f, value: false } : f)),
  };
  const seedOnly = { items: [], pageNumber: 1, pageSize: 100, totalCount: 0, totalPages: 0 };
  const mock = await mockServer(page, {
    overrides: {
      '/v3.0/api/settings/fields': { status: 200, body: firstRun },
      '/v3.0/api/endpoints': { status: 200, body: seedOnly },
    },
  });
  await page.goto(at('/'));
  await expect(page.getByTestId('setup-welcome')).toBeVisible();
  await page.getByRole('button', { name: 'Skip for now' }).click();
  await expect(page.getByTestId('setup-welcome')).toHaveCount(0);
  expect(mock.requests).toContain('PATCH /v3.0/api/settings');
});

test('signs in with an API key and signs out', async ({ page }) => {
  const mock = await mockServer(page, { authenticated: false });
  await page.goto(at('/endpoints'));
  await expect(page).toHaveURL(/\/dashboard\/login/);
  await page.getByLabel('API key').fill('mux_wrong');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('alert')).toBeVisible();
  await page.getByLabel('API key').fill('mux_right');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Endpoints' })).toBeVisible();
  expect(mock.requests).toContain('POST /v3.0/api/session');
  await page.getByTestId('logout').click();
  await expect(page).toHaveURL(/\/dashboard\/login/);
});

test('signs in with a bootstrap code from the fragment and removes it', async ({ page }) => {
  const mock = await mockServer(page, { authenticated: false });
  await page.goto(at('/') + '#code=bc_test');
  await expect(page.getByRole('heading', { level: 1, name: 'Home' })).toBeVisible();
  expect(page.url()).not.toContain('code=');
  expect(mock.requests).toContain('POST /v3.0/api/session');
});

for (const route of PAGES) {
  test(`renders ${route} without errors`, async ({ page }) => {
    const errors = watchErrors(page);
    const mock = await mockServer(page);
    await page.goto(at(route));
    await expect(page.locator('h1, [data-testid="chat-page"]').first()).toBeVisible();
    await page.waitForLoadState('networkidle');
    await expect(page.locator('.banner-danger, [data-testid="error-banner"]')).toHaveCount(0);
    expect(mock.unmocked, 'GET routes without a fixture').toEqual([]);
    expect(errors).toEqual([]);
  });
}

test('approval rules page lists user and project rules and saves an added rule with one PUT', async ({ page }) => {
  const mock = await mockServer(page);
  await page.goto(at('/approval-rules'));
  await expect(page.getByRole('heading', { name: 'Approval rules', level: 1 })).toBeVisible();
  await expect(page.getByText('dotnet test *|dotnet build *')).toBeVisible();
  await expect(page.getByTestId('approval-rules-project')).toContainText('not trusted');
  await page.getByRole('button', { name: 'Add rule' }).click();
  await page.locator('#rule-action').selectOption('deny');
  await page.locator('#rule-tool').fill('run_process');
  await page.locator('#rule-pattern').fill('git push*');
  await page.getByRole('dialog').getByRole('button', { name: 'Save', exact: true }).click();
  await expect.poll(() => mock.requests.filter((r) => r === 'PUT /v3.0/api/settings/approval-rules').length).toBe(1);
});

test('the shell shows health, live status, and the local context', async ({ page }) => {
  await mockServer(page);
  await page.goto(at('/'));
  await expect(page.getByTestId('health-status')).toBeVisible();
  await expect(page.getByTestId('live-status')).toBeVisible();
  await expect(page.getByTestId('relay-chip')).toContainText('Local');
});

test('the sidebar logo keeps its proportions and the nav scrollbar matches the sidebar', async ({ page }) => {
  await mockServer(page);
  await page.goto(at('/'));
  const logo = page.locator('.brand-logo');
  await expect(logo).toBeVisible();
  const shape = await logo.evaluate((img: HTMLImageElement) => ({
    shown: img.clientWidth / img.clientHeight,
    natural: img.naturalWidth / img.naturalHeight,
  }));
  expect(Math.abs(shape.shown - shape.natural)).toBeLessThan(0.1);
  const colors = await page.locator('.sidebar-nav').evaluate((nav) => ({
    scrollbar: getComputedStyle(nav).scrollbarColor,
    sidebar: getComputedStyle(nav.closest('.sidebar')!).backgroundColor,
  }));
  expect(colors.scrollbar.endsWith(colors.sidebar)).toBe(true);
});

test('creates an endpoint with POST and edits it with PATCH and If-Match', async ({ page }) => {
  const mock = await mockServer(page);
  let ifMatch: string | null = null;
  await page.route(/\/v3\.0\/api\/endpoints\/[^/]+$/, async (route) => {
    if (route.request().method() !== 'PATCH') return route.fallback();
    ifMatch = route.request().headers()['if-match'] ?? null;
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ ...route.request().postDataJSON(), id: 'ep_x', revision: 'r3' }),
    });
  });
  await page.goto(at('/endpoints'));
  await page.getByRole('button', { name: 'Add endpoint' }).first().click();
  await page.getByLabel('Name', { exact: true }).fill('e2e-endpoint');
  await page.getByLabel('Model', { exact: true }).fill('test-model');
  await page.getByTestId('endpoint-form-submit').click();
  await expect.poll(() => mock.requests.some((r) => r.startsWith('POST /v3.0/api/endpoints'))).toBe(true);

  await page.locator('tbody tr').first().click();
  await page.getByLabel('Model', { exact: true }).fill('changed-model');
  await page.getByTestId('endpoint-form-submit').click();
  await expect.poll(() => ifMatch).not.toBeNull();
});

test('opens a saved session in chat from /chat?session=', async ({ page }) => {
  const sessions = fixture('/v3.0/api/sessions')!.body as { items: { id: string; title: string }[] };
  const first = sessions.items[0];
  const mock = await mockServer(page);
  await page.goto(at('/chat') + '?session=' + encodeURIComponent(first.id));
  await expect.poll(() => mock.requests.some((r) => r.startsWith('GET /v3.0/api/sessions/' + first.id))).toBe(true);
  expect(mock.unmocked).toEqual([]);
});

test('the Home page shows the external services card', async ({ page }) => {
  await mockServer(page);
  await page.goto(at('/'));
  await expect(page.getByTestId('home-external')).toBeVisible();
  await expect(page.getByTestId('home-kpis')).toBeVisible();
});

test('imports MCP servers from other tools: user servers checked, project and secrets opt-in', async ({ page }) => {
  const server = (name: string, command: string) => ({
    name,
    transport: 'stdio',
    command,
    args: [],
    env: [],
    authType: 'none',
    authSecretSet: false,
  });
  const cand = (id: string, extra: Record<string, unknown>) => ({
    id,
    source: 'cursor',
    sourceName: 'Cursor',
    scope: 'user',
    sourceKey: 'cursor:user',
    path: '/home/u/.cursor/mcp.json',
    name: id.split(':')[2],
    status: 'new',
    reasonCode: null,
    reason: null,
    importable: true,
    warnings: [],
    secrets: [],
    server: server(id.split(':')[2], 'npx'),
    ...extra,
  });
  const report = (sourceKey: string, scope: string, path: string) => ({
    source: 'cursor',
    sourceName: 'Cursor',
    scope,
    sourceKey,
    path,
    exists: true,
    error: null,
    serverCount: 1,
    importableCount: 1,
    decision: null,
    decidedUtc: null,
  });
  const scan = {
    projectDirectory: null,
    sources: [
      report('cursor:user', 'user', '/home/u/.cursor/mcp.json'),
      report('cursor:project', 'project', '/repo/.cursor/mcp.json'),
    ],
    candidates: [
      cand('cursor:user:github', { secrets: [{ field: 'env', key: 'GITHUB_TOKEN', reference: '${GITHUB_TOKEN}' }] }),
      cand('cursor:user:old', { status: 'duplicate', reasonCode: 'duplicate-name', reason: 'dup', importable: false }),
      cand('cursor:project:repo', { scope: 'project', sourceKey: 'cursor:project', path: '/repo/.cursor/mcp.json' }),
    ],
  };
  let posted: Record<string, unknown> | null = null;
  const mock = await mockServer(page, {
    overrides: {
      '/v3.0/api/mcp/import/candidates': { status: 200, body: scan },
      'POST /v3.0/api/mcp/import': async (route) => {
        posted = route.request().postDataJSON() as Record<string, unknown>;
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            dryRun: false,
            imported: [scan.candidates[0]],
            skipped: [],
            declined: [],
            errors: [],
          }),
        });
      },
    },
  });
  await page.goto(at('/mcp-servers'));
  await page.getByTestId('mcp-import-open').click();
  const modal = page.getByTestId('mcp-import');
  await expect(modal.getByText('mux already has a server with this name.')).toBeVisible();
  await expect(modal.locator('#mcp-import-cursor\\:user\\:github')).toBeChecked();
  await expect(modal.locator('#mcp-import-cursor\\:user\\:old')).toBeDisabled();
  await expect(modal.locator('#mcp-import-cursor\\:project\\:repo')).not.toBeChecked();
  await expect(modal.locator('#mcp-import-secrets-cursor\\:user\\:github')).not.toBeChecked();
  await modal.locator('#mcp-import-cursor\\:project\\:repo').check();
  await page.getByRole('button', { name: 'Import selected' }).click();
  await expect(modal).toHaveCount(0);
  expect(posted).toEqual({ candidates: ['cursor:user:github', 'cursor:project:repo'], includeSecrets: [] });
  expect(mock.requests).toContain('POST /v3.0/api/mcp/import');
});
