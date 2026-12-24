import { expect, test, type Page } from '@playwright/test';
import { field, signIn } from './support/app';
import { addCompany, confirm, dialog, fill, openList, rowAction, rowWith, save, toast, workIn } from './support/administration';
import { USERS } from './support/users';

// Financial years and periods through the screens: the life cycle, what the header shows of it, and what is refused.

// The header's own: a list on the page may have a select of its own for the year.
const header = (page: Page) => page.getByRole('group', { name: 'Working context' });
const periodSelect = (page: Page) => header(page).getByRole('combobox', { name: /^Financial period/ });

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

const yearSelect = (page: Page) => header(page).getByRole('combobox', { name: /^Financial year/ });

test.describe('Financial management', () => {
  test.describe.configure({ timeout: 180_000 });

  test('a company is made with this year\'s financial year and period, which the header offers from the first moment', async ({ page }) => {
    await signIn(page, USERS.administrator);
    const { name: company } = await addCompany(page, 'FIY');
    await workIn(page, company);

    const now = new Date();
    const year = now.getUTCFullYear();
    const month = String(now.getUTCMonth() + 1).padStart(2, '0');
    const monthName = now.toLocaleString('en-US', { month: 'long', timeZone: 'UTC' });

    // Nothing was chosen or made by hand: the header has the year, and the period that holds today, with its status in words.
    await expect(yearSelect(page)).toContainText(`Financial year ${year}`);
    await expect(periodSelect(page)).toContainText(`${monthName} ${year}`);
    await expect(page.getByRole('group', { name: 'Working context' })).toContainText('Open');

    // The year is open, with its twelve months; the month that holds today is open and the others are drafts, to be opened when they are needed.
    await page.goto('/administration/financial-years');
    await expect(rowWith(page, `FY${year}`)).toContainText('Open');
    await expect(rowWith(page, `FY${year}`)).toContainText('12');

    await page.goto('/administration/financial-periods');
    await expect(rowWith(page, `${year}-${month}`)).toContainText('Open');
    const other = month === '01' ? '02' : '01';
    await expect(rowWith(page, `${year}-${other}`)).toContainText('Draft');
  });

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

    // The list shows the periods of the year in the header, which is this year's (the company was made with it): the year that was just added is asked for.
    await page.goto('/administration/financial-periods?year=all&q=2031-01');
    const january = rowWith(page, '2031-01');
    await expect(january).toContainText('Draft');
    await rowAction(page, january, 'Open');
    await confirm(page, 'Open');
    await expect(rowWith(page, '2031-01')).toContainText('Open');

    // The header offers the year, and with it the period that is open, with its status in words: it keeps this year's until a person chooses the other.
    await expect(async () => {
      await page.reload();
      await yearSelect(page).click();
      await expect(page.getByRole('option', { name: /FY2031/ })).toBeVisible({ timeout: 3_000 });
    }).toPass({ timeout: 30_000, intervals: [1_000, 2_000, 3_000] });
    await page.getByRole('option', { name: /FY2031/ }).click();
    await expect(periodSelect(page)).toContainText('January 2031'); // choosing a year proposes the period of it that is open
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
    await expect(toast(page, /deleted/)).toBeVisible();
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
