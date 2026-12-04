import { defineConfig, devices } from '@playwright/test';

// Functional and visual checks against the built dashboard (npm run build first), served the way Mux.Server serves
// it (scripts/serve-dist.mjs) with every API and WebSocket call mocked from fixtures (tests/e2e/mock.ts).
const baseURL = 'http://127.0.0.1:4174';

export default defineConfig({
  testDir: './tests/e2e',
  timeout: 45_000,
  fullyParallel: true,
  reporter: [['list']],
  use: { baseURL, trace: 'retain-on-failure' },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: {
    command: 'node scripts/serve-dist.mjs 4174',
    url: baseURL + '/dashboard/',
    reuseExistingServer: !process.env.CI,
    timeout: 30_000,
  },
});
