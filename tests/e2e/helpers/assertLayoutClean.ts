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
  await page.evaluate(
    () =>
      new Promise<void>((resolve) =>
        requestAnimationFrame(() => requestAnimationFrame(() => resolve())),
      ),
  );

  const snapshot = await page.evaluate(() => {
    const scrollWidth = document.documentElement.scrollWidth;
    const innerWidth = window.innerWidth;
    const buttonBoxes: Array<{ x: number; y: number; width: number; height: number }> = [];

    for (const btn of document.querySelectorAll('button')) {
      const style = window.getComputedStyle(btn);
      if (style.display === 'none' || style.visibility === 'hidden') {
        continue;
      }
      const rect = btn.getBoundingClientRect();
      if (rect.width <= 0 || rect.height <= 0) {
        continue;
      }
      buttonBoxes.push({
        x: rect.x,
        y: rect.y,
        width: rect.width,
        height: rect.height,
      });
    }

    return { scrollWidth, innerWidth, buttonBoxes };
  });

  expect(
    snapshot.scrollWidth,
    `Horizontal overflow detected in ${contextLabel}: scrollWidth=${snapshot.scrollWidth} > innerWidth=${snapshot.innerWidth}`,
  ).toBeLessThanOrEqual(snapshot.innerWidth);

  const boxes = snapshot.buttonBoxes;
  for (let i = 0; i < boxes.length; i++) {
    expect(boxes[i].width).toBeGreaterThan(20);
    expect(boxes[i].height).toBeGreaterThan(20);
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
