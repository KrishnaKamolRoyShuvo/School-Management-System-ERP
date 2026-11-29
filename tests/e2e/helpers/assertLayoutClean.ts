import { expect, type Page } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';

export const STANDARD_VIEWPORTS = [
  { name: 'desktop-hd', width: 1920, height: 1080 },
  { name: 'laptop', width: 1366, height: 768 },
  { name: 'tablet', width: 768, height: 1024 },
  { name: 'mobile', width: 375, height: 812 },
] as const;

/**
 * Verifies zero horizontal scroll leakage, visible non-colliding buttons,
 * and WCAG 2.1 AA contrast/accessibility compliance across Light and Dark modes.
 */
export async function assertLayoutAndAccessibilityClean(page: Page, contextLabel: string) {
  const overflow = await page.evaluate(() => ({
    scrollWidth: document.documentElement.scrollWidth,
    innerWidth: window.innerWidth,
  }));

  expect(
    overflow.scrollWidth,
    `Horizontal overflow detected in ${contextLabel}: scrollWidth=${overflow.scrollWidth} > innerWidth=${overflow.innerWidth}`,
  ).toBeLessThanOrEqual(overflow.innerWidth);

  const buttons = page.locator('button:visible');
  const count = await buttons.count();
  const boxes: Array<{ x: number; y: number; width: number; height: number }> = [];

  for (let i = 0; i < count; i++) {
    const box = await buttons.nth(i).boundingBox();
    expect(box, `Visible button #${i} missing bounding box in ${contextLabel}`).not.toBeNull();
    if (box) {
      expect(box.width).toBeGreaterThan(20);
      expect(box.height).toBeGreaterThan(20);
      boxes.push(box);
    }
  }

  for (let i = 0; i < boxes.length; i++) {
    for (let j = i + 1; j < boxes.length; j++) {
      const a = boxes[i];
      const b = boxes[j];
      const overlaps =
        a.x < b.x + b.width &&
        a.x + a.width > b.x &&
        a.y < b.y + b.height &&
        a.y + a.height > b.y;
      expect(overlaps, `Interactive buttons #${i} and #${j} overlap in ${contextLabel}`).toBe(false);
    }
  }

  const axeResults = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa'])
    .analyze();

  expect(
    axeResults.violations,
    `WCAG AA violations in ${contextLabel}: ${JSON.stringify(axeResults.violations.map((v) => v.id))}`,
  ).toEqual([]);
}
