import { expect, test, type Page } from '@playwright/test';
import { mainMenu, menuSection, openMenuGroup, signIn } from './support/app';
import { rowWith } from './support/administration';

// The demonstration script (docs/demo-script.md) as a test: the demonstration data that scripts/dev/seed-demo.mjs makes, and what each of its people sees.
// It needs that data and the password that was chosen for it, so it is skipped when there is none:
//   ERP_DEMO_PASSWORD='...' node scripts/dev/seed-demo.mjs && ERP_DEMO_PASSWORD='...' npm run e2e -- e2e/demo.e2e.ts

const password = process.env['ERP_DEMO_PASSWORD'];
test.skip(!password, 'Set ERP_DEMO_PASSWORD to the password the demonstration data was made with.');

const as = (page: Page, username: string) => signIn(page, { username }, { password });
const bar = (page: Page) => page.getByRole('group', { name: 'Working context' });
const link = (page: Page, name: string) => mainMenu(page).getByRole('link', { name, exact: true });

/** The section Basic and the menu in it that holds several pages (Financial Management) open when they are pressed. */
async function openFinancialManagement(page: Page): Promise<void> {
  await openMenuGroup(page, 'Basic');
  await openMenuGroup(page, 'Financial Management');
}

test.describe('The demonstration', () => {
  test.describe.configure({ timeout: 90_000 });

  test('the administrator starts in Dubai in December 2026, open, and has the whole menu', async ({ page }) => {
    await as(page, 'demo.admin');

    await expect(bar(page)).toContainText('Northwind Trading LLC');
    await expect(bar(page)).toContainText('Dubai Head Office');
    await expect(bar(page)).toContainText('December 2026');
    await expect(bar(page)).toContainText('Open');
    for (const section of ['Basic', 'Activity', 'Report', 'Settings']) {
      await expect(menuSection(page, 'Administration', section)).toBeVisible();
    }
    await openFinancialManagement(page);
    await openMenuGroup(page, 'Activity');
    for (const name of ['Company', 'Branch', 'User', 'Role', 'Financial Year', 'Financial Period', 'Activity Log', 'Theme']) {
      await expect(link(page, name)).toBeVisible();
    }
  });

  test('2026 has twelve periods, three locked, eight closed and one open; 2027 is a draft', async ({ page }) => {
    await as(page, 'demo.admin');

    await page.goto('/administration/financial-periods?q=2026-');
    await expect(rowWith(page, '2026-01')).toContainText('Locked');
    await expect(rowWith(page, '2026-03')).toContainText('Locked');
    await expect(rowWith(page, '2026-04')).toContainText('Closed');
    await expect(rowWith(page, '2026-11')).toContainText('Closed');
    await expect(rowWith(page, '2026-12')).toContainText('Open');

    await page.goto('/administration/financial-years');
    await expect(rowWith(page, 'FY2026')).toContainText('Open');
    await expect(rowWith(page, 'FY2027')).toContainText('Draft');
  });

  test('the accountant runs the periods but cannot lock one, and does not see the people or the roles', async ({ page }) => {
    await as(page, 'maya.accountant');

    await openFinancialManagement(page);
    await expect(link(page, 'Financial Period')).toBeVisible();
    await expect(link(page, 'User')).toHaveCount(0);
    await expect(link(page, 'Role')).toHaveCount(0);

    await page.goto('/administration/financial-periods?q=2026-06');
    const june = rowWith(page, '2026-06');
    await expect(june).toContainText('Closed');
    // What the status allows and she holds: she may reopen it, not lock it (and not edit or delete it: the row has only what she can do).
    await expect(june.getByRole('button', { name: /^Reopen,/ })).toBeVisible();
    await expect(june.getByRole('button', { name: /^Lock,/ })).toHaveCount(0);
    await expect(june.getByRole('button', { name: /^More actions/ }).or(june.getByRole('menuitem', { name: /^Lock/ }))).toHaveCount(0);
  });

  test('the viewer sees the companies and branches of her own company and nothing else of Administration', async ({ page }) => {
    await as(page, 'lena.viewer');

    await openMenuGroup(page, 'Basic');
    await expect(link(page, 'Company')).toBeVisible();
    await expect(link(page, 'Branch')).toBeVisible();
    for (const name of ['User', 'Role', 'Financial Year', 'Activity Log']) {
      await expect(link(page, name)).toHaveCount(0);
    }
    await page.goto('/administration/companies');
    await expect(rowWith(page, 'CTR')).toBeVisible();
    await expect(rowWith(page, 'NWT')).toHaveCount(0);
    await expect(page.getByRole('button', { name: 'Add company' })).toHaveCount(0);
  });

  test('the auditor reads the activity log and can change nothing', async ({ page }) => {
    await as(page, 'sara.auditor');

    await openMenuGroup(page, 'Activity');
    await expect(link(page, 'Activity Log')).toBeVisible();
    await page.goto('/administration/activity-log');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Activity log');
    await expect(page.getByRole('table', { name: 'Activity log' }).getByRole('row').nth(1)).toBeVisible();

    await page.goto('/administration/companies');
    await expect(page.getByRole('button', { name: 'Add company' })).toHaveCount(0);
    await expect(rowWith(page, 'NWT')).toBeVisible();
    await expect(rowWith(page, 'CTR')).toBeVisible();
  });
});
