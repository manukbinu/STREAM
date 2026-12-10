import { expect, test, type Page } from '@playwright/test';
import { violations } from './support/axe';

// The UI kit shows the working-context bar of the header in every state it can be in (the real application has no company yet, so it
// can only show one of them). These tests walk the kit with the keyboard alone, as someone who does not use a mouse would.

const state = (page: Page, name: string) => page.getByRole('region', { name, exact: true });
const bar = (page: Page, name: string) => state(page, name).getByRole('group', { name: 'Working context' });
const lastChoice = (page: Page) => page.getByRole('status').filter({ hasText: 'Last choice' });

for (const scheme of ['light', 'dark'] as const) {
  test.describe(`the working-context bar, ${scheme}`, () => {
    test.skip(process.env['E2E_PRODUCTION'] === '1', 'The UI kit is in development builds only.');

    test.beforeEach(async ({ page }) => {
      await page.emulateMedia({ colorScheme: scheme });
      await page.goto('/dev/ui-kit');
      await expect(state(page, 'Ready')).toBeVisible();
    });

    test('can be used by the keyboard alone: open, move, choose, close, and on to the next', async ({ page }) => {
      const ready = bar(page, 'Ready');
      const company = ready.getByRole('combobox', { name: /^Company/ });
      const branch = ready.getByRole('combobox', { name: /^Branch/ });

      await company.focus();
      await expect(company).toBeFocused();
      await page.keyboard.press('Enter');
      await expect(page.getByRole('listbox')).toBeVisible();

      await page.keyboard.press('ArrowDown');
      await page.keyboard.press('Enter');
      await expect(page.getByRole('listbox')).toBeHidden();
      await expect(company).toBeFocused();
      await expect(company).toContainText('Contoso Ltd');
      await expect(lastChoice(page)).toContainText('company 2 in "ready"');

      await page.keyboard.press('Tab');
      await expect(branch).toBeFocused();
      await page.keyboard.press('ArrowDown');
      await expect(page.getByRole('listbox')).toBeVisible();
      // Nairobi is not available: the arrows step over it.
      await page.keyboard.press('ArrowDown');
      await page.keyboard.press('ArrowDown');
      await page.keyboard.press('Enter');
      await expect(branch).toContainText('Lagos');
      await expect(branch).toBeFocused();
    });

    test('closes with Escape without choosing, and gives the focus back', async ({ page }) => {
      const company = bar(page, 'Ready').getByRole('combobox', { name: /^Company/ });
      await company.focus();
      await page.keyboard.press('ArrowDown');
      await expect(page.getByRole('listbox')).toBeVisible();

      await page.keyboard.press('ArrowDown');
      await page.keyboard.press('Escape');

      await expect(page.getByRole('listbox')).toBeHidden();
      await expect(company).toBeFocused();
      await expect(company).toContainText('Northwind Traders');
    });

    test('says what is wrong in each state, and says it as text', async ({ page }) => {
      await expect(bar(page, 'No company yet')).toContainText('No company yet');
      // The phone button repeats the status, hidden at this width: it is the one that is drawn that counts.
      await expect(bar(page, 'Closed period').getByText('Closed', { exact: true }).filter({ visible: true })).toBeVisible();
      await expect(bar(page, 'Locked period').getByText('Locked', { exact: true }).filter({ visible: true })).toBeVisible();
      await expect(bar(page, 'No branch assigned').getByRole('combobox', { name: /^Branch/ })).toBeDisabled();
      await expect(bar(page, 'No financial year').getByRole('combobox', { name: /^Financial year/ })).toBeDisabled();
      await expect(bar(page, 'No open period').getByRole('combobox', { name: /^Financial period/ })).toContainText('No open period');
      await expect(bar(page, 'One company, one branch').getByRole('combobox', { name: /^Company/ })).toHaveAttribute('aria-readonly', 'true');
    });

    test('offers another try when the lists could not be loaded, and then shows them', async ({ page }) => {
      const failed = bar(page, 'Could not load');
      await expect(failed.getByRole('alert')).toContainText('could not be loaded');

      await failed.getByRole('button', { name: 'Try again' }).focus();
      await page.keyboard.press('Enter');

      await expect(bar(page, 'Could not load').getByRole('combobox', { name: /^Company/ })).toBeVisible();
    });

    test('has no accessibility violations in any state, with colour contrast', async ({ page }) => {
      expect(await violations(page, { scope: 'erp-kit-shell', ignore: ['region'] })).toEqual([]);
    });
  });
}
