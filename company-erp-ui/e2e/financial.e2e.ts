import { expect, test, type Page } from '@playwright/test';
import { field, signIn } from './support/app';
import { addCompany, confirm, dialog, fill, openList, rowAction, rowWith, save, toast, workIn } from './support/administration';
import { USERS } from './support/users';

// Financial years and periods through the screens: the life cycle, what the header shows of it, and what is refused.

const periodSelect = (page: Page) => page.getByRole('combobox', { name: /^Financial period/ });

/** Adds a year of the given calendar year to the company in the header, with its twelve monthly periods. */
async function addYear(page: Page, code: string, start: string, end: string): Promise<void> {
  await page.goto('/administration/financial-years');
  await page.getByRole('button', { name: 'Add financial year' }).first().click();
  await fill(page, { Code: code, Name: `Financial year ${code}` });
  await field(page, 'Start date').fill(start);
  await field(page, 'End date').fill(end);
  await save(page);
  await expect(toast(page, 'Financial year added.')).toBeVisible();
}

test.describe('Financial management', () => {
  test.describe.configure({ timeout: 180_000 });

  test('a year is added with its twelve periods and opened; a period is opened, shown in the header, closed and reopened with a reason', async ({ page }) => {
    await signIn(page, USERS.administrator);
    const { name: company } = await addCompany(page, 'FIN');
    await workIn(page, company);

    await addYear(page, 'FY2031', '2031-01-01', '2031-12-31');
    const year = rowWith(page, 'FY2031');
    await expect(year).toContainText('Draft');
    await expect(year).toContainText('12');

    // Opening a year asks first, and the periods are still to be opened one by one.
    await rowAction(page, year, 'Open');
    await confirm(page, 'Open');
    await expect(toast(page, /opened\./)).toBeVisible();
    await expect(rowWith(page, 'FY2031')).toContainText('Open');

    await page.goto('/administration/financial-periods');
    const january = rowWith(page, '2031-01');
    await expect(january).toContainText('Draft');
    await rowAction(page, january, 'Open');
    await confirm(page, 'Open');
    await expect(rowWith(page, '2031-01')).toContainText('Open');

    // The header offers the period that is open, with its status in words.
    await expect(async () => {
      await page.reload();
      await expect(periodSelect(page)).toContainText('January 2031', { timeout: 3_000 });
    }).toPass({ timeout: 30_000, intervals: [1_000, 2_000, 3_000] });
    await expect(page.getByRole('group', { name: 'Working context' })).toContainText('Open');

    // Closing it, then reopening it: the reopening is asked for in words, and says why.
    await rowAction(page, rowWith(page, '2031-01'), 'Close');
    await confirm(page, 'Close');
    await expect(rowWith(page, '2031-01')).toContainText('Closed');

    await rowAction(page, rowWith(page, '2031-01'), 'Reopen');
    const question = page.getByRole('alertdialog');
    await expect(question.getByRole('button', { name: 'Reopen' })).toBeDisabled();
    await question.getByRole('textbox', { name: /^Reason/ }).fill('A late supplier invoice came in.');
    await question.getByRole('button', { name: 'Reopen' }).click();
    await expect(toast(page, /reopened\./)).toBeVisible();
    await expect(rowWith(page, '2031-01')).toContainText('Open');
  });

  test('a year that overlaps another is refused beside its dates, and a draft year can be deleted and brought back', async ({ page }) => {
    await signIn(page, USERS.administrator);
    const { name: company } = await addCompany(page, 'FIO');
    await workIn(page, company);
    await addYear(page, 'FY2032', '2032-01-01', '2032-12-31');

    await page.getByRole('button', { name: 'Add financial year' }).first().click();
    await fill(page, { Code: 'FY2032B', Name: 'Overlapping year' });
    await field(page, 'Start date').fill('2032-06-01');
    await field(page, 'End date').fill('2033-05-31');
    await dialog(page).getByRole('button', { name: 'Save', exact: true }).click();
    await expect(dialog(page)).toContainText(/overlap/i);
    await expect(dialog(page)).toBeVisible();
    // Leaving a form with something typed in it asks first.
    await dialog(page).getByRole('button', { name: 'Cancel' }).click();
    await confirm(page, 'Discard');
    await expect(dialog(page)).toBeHidden();

    // Only a year that was never opened can be deleted; deleting asks first and it can be brought back.
    await openList(page, '/administration/financial-years', 'FY2032');
    await rowAction(page, rowWith(page, 'FY2032'), 'Delete');
    await confirm(page, 'Delete');
    await expect(rowWith(page, 'FY2032')).toHaveCount(0);

    await page.goto('/administration/financial-years?status=deleted&q=FY2032');
    await rowAction(page, rowWith(page, 'FY2032'), 'Restore');
    await expect(toast(page, /restored/)).toBeVisible();
  });

  test('a year cannot be opened while its periods leave a gap, and says why', async ({ page }) => {
    await signIn(page, USERS.administrator);
    const { name: company } = await addCompany(page, 'FIG');
    await workIn(page, company);

    // A year with no periods at all has nothing covering it.
    await page.goto('/administration/financial-years');
    await page.getByRole('button', { name: 'Add financial year' }).first().click();
    await fill(page, { Code: 'FY2034', Name: 'Year with no periods' });
    await field(page, 'Start date').fill('2034-01-01');
    await field(page, 'End date').fill('2034-12-31');
    await dialog(page).getByRole('radio', { name: 'None' }).click();
    await save(page);
    await expect(toast(page, 'Financial year added.')).toBeVisible();

    await rowAction(page, rowWith(page, 'FY2034'), 'Open');
    await confirm(page, 'Open');
    await expect(toast(page, /cover|gap|period/i)).toBeVisible();
    await expect(rowWith(page, 'FY2034')).toContainText('Draft');
  });
});
