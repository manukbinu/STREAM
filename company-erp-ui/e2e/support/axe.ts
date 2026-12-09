import type { Page } from '@playwright/test';

const AXE = require.resolve('axe-core/axe.min.js');

interface AxeResults {
  violations: { id: string; help: string; nodes: { target: string[] }[] }[];
}

/**
 * Runs axe in the real page, with colour contrast on (jsdom cannot measure it), over the whole page or just `scope`, leaving out the rules in `ignore` (a popup is drawn in the overlay container outside the page's landmarks, so the "region" rule cannot apply to it). Whatever it finds is a
 * violation; what it cannot decide (text over the canvas gradient) it reports as "incomplete", which is not counted here and is judged by the
 * token audit instead. Resolves to one line per violation; an empty list is a clean page.
 */
export async function violations(page: Page, options: { scope?: string; ignore?: readonly string[] } = {}): Promise<string[]> {
  await page.addScriptTag({ path: AXE });
  const results = await page.evaluate(
    async ({ scope, ignore }) => {
      const axe = (window as unknown as { axe: { run: (context?: unknown, options?: unknown) => Promise<AxeResults> } }).axe;
      const rules = Object.fromEntries(ignore.map((id) => [id, { enabled: false }]));
      return axe.run(scope ? { include: [scope] } : document, { rules });
    },
    { scope: options.scope ?? null, ignore: options.ignore ?? [] },
  );
  return results.violations.map((violation) => `${violation.id}: ${violation.help} (${violation.nodes.map((node) => node.target.join(' ')).join(' | ')})`);
}
