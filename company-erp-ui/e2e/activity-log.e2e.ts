import { expect, test, type Page } from '@playwright/test';
import { signIn } from './support/app';
import { addCompany, confirm, dialog, fill, openList, rowAction, rowWith, save, toast } from './support/administration';
import { USERS } from './support/users';

// What people do is written to the activity log by the platform, and read here: who did it, what changed, and the history of a record.
// Events reach the Audit service through the outbox a few seconds after the change, so these tests look again until they arrive.

const searchBox = (page: Page) => page.getByRole('searchbox', { name: 'Search the activity log' });

/** Searches the log and looks again until `check` holds (an event reaches the log a few seconds after the change that made it). */
async function searchUntil(page: Page, text: string, check: () => Promise<void>): Promise<void> {
  await page.goto(`/administration/activity-log?q=${encodeURIComponent(text)}`);
  await expect(async () => {
    await page.reload();
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Activity log');
    await check();
  }).toPass({ timeout: 40_000, intervals: [1_000, 2_000, 3_000] });
}

test.describe('Activity log', () => {
  test.describe.configure({ timeout: 150_000 });

  test('what an administrator did is in the log with who did it, and an entry opens with what changed', async ({ page }) => {
    await signIn(page, USERS.administrator);
    const { code, name } = await addCompany(page, 'LOG');

    // Change it, so that there is a before and an after.
    await openList(page, '/administration/companies', code);
    await rowAction(page, rowWith(page, code), 'Edit');
    await dialog(page).getByLabel(/^Name\b/).fill(`${name} Renamed`);
    await save(page);
    await expect(toast(page, 'Company saved.')).toBeVisible();

    await searchUntil(page, code, async () => {
      await expect(rowWith(page, /Created/)).toBeVisible({ timeout: 2_000 });
      await expect(rowWith(page, /Updated/)).toBeVisible({ timeout: 2_000 });
    });

    // Who did it is in a column of its own.
    await expect(rowWith(page, /Created/).first()).toContainText(USERS.administrator.username);

    // The entry opens over the list with what changed: the name before and after.
    await rowAction(page, rowWith(page, /Updated/).first(), 'View');
    await expect(page).toHaveURL(/[?&]view=\d+/);
    await expect(dialog(page)).toContainText(`${name} Renamed`);
    await expect(dialog(page)).toContainText(name);
    await expect(dialog(page)).toContainText(USERS.administrator.username);

    // The history of the record it is about opens from the entry: every entry about it, oldest first.
    await dialog(page).getByRole('button', { name: 'History of this record' }).click();
    const history = dialog(page).last();
    await expect(history).toContainText(/Created/);
    await expect(history).toContainText(/Updated/);
  });

  test('a person\'s own activity is a tab of their record, and a search that matches nothing says so', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await openList(page, '/administration/users', USERS.administrator.username);
    await rowAction(page, rowWith(page, USERS.administrator.username), 'View');
    await dialog(page).getByRole('tab', { name: 'Activity' }).click();
    // They have signed in, so there is something to read.
    await expect(dialog(page).getByRole('list').first()).toBeVisible();
    await page.keyboard.press('Escape');

    await page.goto('/administration/activity-log?q=zzz-nothing-matches-this-zzz');
    await expect(page.getByText('No entry matches')).toBeVisible();
    await expect(searchBox(page)).toHaveValue('zzz-nothing-matches-this-zzz');
  });

  test('a person who may not read the log is not offered it', async ({ page }) => {
    await signIn(page, USERS.member);

    await expect(page.getByRole('navigation', { name: 'Main menu' }).getByRole('link', { name: 'Activity Log' })).toHaveCount(0);
  });
});
