import axe from 'axe-core';

/**
 * Fails the test, with a readable list, if axe finds an accessibility violation in `element`.
 *
 * jsdom has no layout engine, so axe cannot measure colour contrast here; that is audited on the design tokens themselves
 * (tools/theme-tokens.test.mjs). The "region" rule asks for page landmarks, which a single component has no business adding.
 */
export async function expectNoAxeViolations(element: Element): Promise<void> {
  const results = await axe.run(element, {
    rules: { 'color-contrast': { enabled: false }, region: { enabled: false } },
  });

  const violations = results.violations.map(
    (violation) => `${violation.id}: ${violation.help} (${violation.nodes.map((node) => node.target.join(' ')).join(' | ')})`,
  );
  expect(violations).toEqual([]);
}
