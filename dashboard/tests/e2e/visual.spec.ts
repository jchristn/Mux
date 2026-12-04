import { existsSync } from 'node:fs';
import { expect, test, type Page } from '@playwright/test';
import { mockServer, now } from './mock';
import { PAGES, at } from './routes';

// Screenshot baselines at three widths in both themes. Baselines are per platform (`*-chromium-darwin.png` beside
// this file, recorded on macOS with `npx playwright test tests/e2e/visual.spec.ts --update-snapshots`); a platform
// without baselines (Linux until a Linux baseline run) skips the comparison but still checks for horizontal overflow.

const VIEWPORTS = [
  { name: 'desktop', width: 1280, height: 860 },
  { name: 'tablet', width: 768, height: 1024 },
  { name: 'mobile', width: 390, height: 844 },
];
const THEMES = ['light', 'dark'] as const;

const shot = (route: string, viewport: string, theme: string) =>
  'mux' + (route === '/' ? '-home' : route.replace(/\//g, '-')) + '-' + viewport + '-' + theme + '.png';

async function settle(page: Page) {
  await page.waitForLoadState('networkidle');
  await page.evaluate(() => document.fonts.ready);
}

for (const viewport of VIEWPORTS) {
  for (const theme of THEMES) {
    test(`pages at ${viewport.name} in ${theme}`, async ({ page }, info) => {
      test.setTimeout(180_000);
      await page.clock.setFixedTime(now);
      await page.setViewportSize({ width: viewport.width, height: viewport.height });
      await page.addInitScript((t) => localStorage.setItem('mux.dashboard.theme', t), theme);
      const mock = await mockServer(page);
      for (const route of [...PAGES, '/login']) {
        if (route === '/login') mock.setAuthenticated(false);
        await page.goto(at(route));
        await settle(page);
        await expect(page.locator('html')).toHaveAttribute('data-theme', theme);
        const overflow = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
        expect(overflow, route + ' scrolls horizontally').toBeLessThanOrEqual(0);
        const file = shot(route, viewport.name, theme);
        if (!existsSync(info.snapshotPath(file)) && (info.config.updateSnapshots === 'none' || process.env.CI)) continue;
        await expect(page).toHaveScreenshot(file, { fullPage: true, maxDiffPixelRatio: 0.01, animations: 'disabled' });
      }
    });
  }
}
