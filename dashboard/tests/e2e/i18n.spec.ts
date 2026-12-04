import { expect, test } from '@playwright/test';
import { mockServer, now } from './mock';
import { PAGES, at } from './routes';

// Pseudo-locale render checks (P4.2): with qps-ploc every visible string is expanded and accented, so text that
// stays plain ASCII is a hard-coded literal that skipped the catalog; qps-rtl flips the document direction. Both must
// render every page without horizontal overflow at 1280 px.

const SAMPLE = ['/', '/endpoints', '/settings', '/requests', '/chat', '/skills'];

test('qps-ploc renders every page through the catalog without overflow', async ({ page }) => {
  test.setTimeout(120_000);
  await page.clock.setFixedTime(now);
  await page.addInitScript(() => localStorage.setItem('mux.dashboard.locale', 'qps-ploc'));
  await mockServer(page);
  for (const route of PAGES) {
    await page.goto(at(route));
    await page.waitForLoadState('networkidle');
    await expect(page.locator('html')).toHaveAttribute('lang', 'qps-ploc');
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
    expect(overflow, route + ' scrolls horizontally').toBeLessThanOrEqual(0);
    const heading = page.locator('h1').first();
    if ((await heading.count()) > 0) await expect(heading, route + ' heading is localized').toHaveText(/[^\x20-\x7e]/);
    // Every navigation label goes through the catalog.
    const plain = await page
      .locator('.sidebar a')
      .evaluateAll((links) => links.map((a) => a.textContent ?? '').filter((s) => s.trim() && /^[\x20-\x7e]+$/.test(s)));
    expect(plain, route + ' sidebar labels').toEqual([]);
  }
});

test('qps-rtl sets the document direction and keeps the layout', async ({ page }) => {
  await page.clock.setFixedTime(now);
  await page.addInitScript(() => localStorage.setItem('mux.dashboard.locale', 'qps-rtl'));
  await mockServer(page);
  for (const route of SAMPLE) {
    await page.goto(at(route));
    await page.waitForLoadState('networkidle');
    await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
    expect(overflow, route + ' scrolls horizontally').toBeLessThanOrEqual(0);
  }
});
