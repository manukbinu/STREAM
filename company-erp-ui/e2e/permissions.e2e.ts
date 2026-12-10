import { expect, test, type Page } from '@playwright/test';
import { signIn, mainMenu, openMenuGroup } from './support/app';
import { addPerson, confirm, dialog, fill, rowAction, rowWith, save, signInAsNewPerson, toast, unique } from './support/administration';
import { USERS } from './support/users';

// What a role grants is chosen in the permission matrix; a person who holds the role can do exactly that, and a change reaches a session that is
// already open without signing in again.

/** Adds a role through the Roles screen and returns its name. */
async function addRole(page: Page): Promise<{ code: string; name: string }> {
  const code = unique('perm').toLowerCase().replace(/[^a-z0-9-]/g, '-');
  const name = `Role ${code}`;
  await page.goto('/administration/roles');
  await page.getByRole('button', { name: 'Add role' }).first().click();
  await fill(page, { Code: code, Name: name });
  await save(page);
  await expect(toast(page, 'Role added.')).toBeVisible();
  return { code, name };
}

/** Opens the role's permission matrix, ticks the boxes (by their accessible names) and saves. */
async function grant(page: Page, role: { code: string; name: string }, boxes: readonly string[]): Promise<void> {
  await page.goto(`/administration/roles?q=${role.code}`);
  await rowAction(page, rowWith(page, role.code), 'Permissions');
  const matrix = dialog(page);
  await expect(matrix.getByRole('treegrid')).toBeVisible();
  for (const name of boxes) {
    await matrix.getByRole('checkbox', { name, exact: true }).check();
  }
  await matrix.getByRole('button', { name: 'Save', exact: true }).click();
  await expect(dialog(page)).toBeHidden();
}

/**
 * Asks the server something, as a person using the Companies screen would (searching), until `check` passes: the services learn of a change of
 * permissions within a couple of seconds, and the application hears of it with the first answer that carries the new version.
 */
async function askUntil(page: Page, check: () => Promise<void>): Promise<void> {
  const search = page.getByRole('searchbox', { name: 'Search companies' });
  await expect(async () => {
    await search.fill(`x${Date.now()}`);
    await check();
  }).toPass({ timeout: 40_000, intervals: [500, 1_000, 2_000] });
}

test.describe('Permissions', () => {
  test.describe.configure({ timeout: 180_000 });

  test('a role is given permissions in the matrix, a person who holds it can do that and no more, and a later change reaches their open session', async ({ page, browser }) => {
    await signIn(page, USERS.administrator);
    const role = await addRole(page);
    await grant(page, role, ['View on Company and everything under it']);

    const person = await addPerson(page);
    await page.goto(`/administration/users?q=${person.username}`);
    await rowAction(page, rowWith(page, person.username), 'Roles and access');
    await dialog(page).getByRole('combobox', { name: /^Roles/ }).click();
    await page.getByRole('option', { name: new RegExp(role.name) }).click();
    await page.keyboard.press('Escape');
    await dialog(page).getByRole('button', { name: 'Save', exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect(toast(page, 'User saved.')).toBeVisible();

    // They sign in in a browser of their own: the menu has what the role grants and nothing else of Administration.
    const them = await signInAsNewPerson(browser, person);
    try {
      await openMenuGroup(them.page, 'Basic'); // so that a link that is missing is missing, and not only out of sight in a closed section
      await expect(mainMenu(them.page).getByRole('link', { name: 'Company' })).toBeVisible();
      await expect(mainMenu(them.page).getByRole('link', { name: 'Branch' })).toHaveCount(0);
      await mainMenu(them.page).getByRole('link', { name: 'Company' }).click();
      await expect(them.page.getByRole('heading', { level: 1 })).toHaveText('Companies');
      await expect(them.page.getByRole('button', { name: 'Add company' })).toHaveCount(0);

      // The administrator gives the role more; the person, who stays signed in, has it as soon as the application hears from the server.
      await grant(page, role, ['View on Branch and everything under it']);
      await askUntil(them.page, () => expect(mainMenu(them.page).getByRole('link', { name: 'Branch' })).toBeVisible({ timeout: 1_500 }));
    } finally {
      await them.close();
    }
  });

  test('a rule given directly to a person takes something away, says why, and is seen in what they may do', async ({ page, browser }) => {
    await signIn(page, USERS.administrator);
    const role = await addRole(page);
    await grant(page, role, ['View on Company and everything under it', 'View on Branch and everything under it']);
    const person = await addPerson(page);
    await page.goto(`/administration/users?q=${person.username}`);
    await rowAction(page, rowWith(page, person.username), 'Roles and access');
    await dialog(page).getByRole('combobox', { name: /^Roles/ }).click();
    await page.getByRole('option', { name: new RegExp(role.name) }).click();
    await page.keyboard.press('Escape');
    await dialog(page).getByRole('button', { name: 'Save', exact: true }).click();
    await expect(dialog(page)).toBeHidden();

    const them = await signInAsNewPerson(browser, person);
    try {
      await openMenuGroup(them.page, 'Basic');
      await expect(mainMenu(them.page).getByRole('link', { name: 'Branch' })).toBeVisible();
      await mainMenu(them.page).getByRole('link', { name: 'Company' }).click();
      await expect(them.page.getByRole('heading', { level: 1 })).toHaveText('Companies');

      // Taking the Branch page away needs a reason, and the reason is kept with the rule.
      await rowAction(page, rowWith(page, person.username), 'Roles and access');
      await dialog(page).getByRole('tab', { name: 'Permissions' }).click();
      await dialog(page).getByRole('combobox', { name: /^Where/ }).click();
      await page.getByRole('option', { name: /Branch/ }).first().click();
      await dialog(page).getByRole('combobox', { name: /^Action/ }).click();
      await page.getByRole('option', { name: 'View', exact: true }).click();
      await dialog(page).getByRole('radio', { name: /Take away|Deny/i }).click();
      await dialog(page).getByRole('button', { name: /^Add/ }).click();
      await expect(dialog(page)).toContainText(/reason/i);
      await dialog(page).getByRole('textbox', { name: /^Reason/ }).fill('Not needed for their work.');
      await dialog(page).getByRole('button', { name: /^Add/ }).click();
      await expect(dialog(page)).toContainText('Not needed for their work.');

      // Their open session loses the page as soon as it hears from the server.
      await askUntil(them.page, () => expect(mainMenu(them.page).getByRole('link', { name: 'Branch' })).toHaveCount(0, { timeout: 1_500 }));

      // What they may do, as the server works it out, says it was taken away directly.
      await dialog(page).getByRole('button', { name: /Effective permissions/i }).click();
      await expect(page.getByRole('treegrid').last()).toContainText(/directly/i);
      await confirm(page, 'Discard').catch(() => undefined);
    } finally {
      await them.close();
    }
  });
});
