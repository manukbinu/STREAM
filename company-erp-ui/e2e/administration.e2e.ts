import { expect, test } from '@playwright/test';
import { field, signIn } from './support/app';
import { addCompany, addCompanyWithBranch, confirm, dialog, fill, openList, rowAction, rowWith, save, toast, unique } from './support/administration';
import { USERS } from './support/users';

test.describe('Companies', () => {
  test('an administrator adds, looks at, changes, switches off, deletes and restores a company', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await page.goto('/administration/companies');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Companies');

    const { code, name } = await addCompany(page);
    await openList(page, '/administration/companies', code);
    const row = rowWith(page, code);
    await expect(row).toContainText(name);
    await expect(row).toContainText('Active');

    // Looking at it: a link opens the record over the list, and the address says which.
    await row.getByRole('link', { name: code }).click();
    await expect(page).toHaveURL(/[?&]view=\d+/);
    await expect(dialog(page)).toContainText(name);

    // A view goes on to an edit in the same place.
    await dialog(page).getByRole('button', { name: 'Edit' }).click();
    await expect(page).toHaveURL(/[?&]edit=\d+/);
    await field(page, 'Name').fill(`${name} Group`);
    await save(page);
    await expect(toast(page, 'Company saved.')).toBeVisible();
    await expect(page).not.toHaveURL(/[?&](view|edit)=/);
    await expect(rowWith(page, code)).toContainText(`${name} Group`);

    // Switching it off asks first, and says so in words.
    await rowAction(page, rowWith(page, code), 'Deactivate');
    await confirm(page, 'Deactivate');
    await expect(toast(page, /switched off/)).toBeVisible();
    await expect(rowWith(page, code)).toContainText('Inactive');

    // Deleting asks first; a deleted company is in no list until it is asked for, and comes back with Restore.
    await rowAction(page, rowWith(page, code), 'Delete');
    await confirm(page, 'Delete');
    await expect(toast(page, /deleted/)).toBeVisible();
    await expect(rowWith(page, code)).toHaveCount(0);

    await page.goto(`/administration/companies?status=deleted&q=${code}`);
    await expect(rowWith(page, code)).toContainText('Deleted');
    await rowAction(page, rowWith(page, code), 'Restore');
    await expect(toast(page, /restored/)).toBeVisible();
  });

  test('a code that is taken is refused beside the code, and the form stays open', async ({ page }) => {
    await signIn(page, USERS.administrator);
    const { code } = await addCompany(page);

    await page.getByRole('button', { name: 'Add company' }).first().click();
    await fill(page, { Code: code, Name: 'Another company' });
    await dialog(page).getByRole('button', { name: 'Save', exact: true }).click();

    await expect(dialog(page)).toContainText(/already/i);
    await expect(dialog(page)).toBeVisible();
    await dialog(page).getByRole('button', { name: 'Cancel' }).click();
  });

  test('a company needs a code and a name, and the form says so before it asks the server', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await page.goto('/administration/companies');

    await page.getByRole('button', { name: 'Add company' }).first().click();
    await dialog(page).getByRole('button', { name: 'Save', exact: true }).click();

    await expect(dialog(page)).toContainText('Code is required.');
    await expect(dialog(page)).toContainText('Name is required.');
    await dialog(page).getByRole('button', { name: 'Cancel' }).click();
    await expect(dialog(page)).toBeHidden();
  });

  test('a link to a record opens it over the list, Back closes it, and a record that is not there says so', async ({ page }) => {
    await signIn(page, USERS.administrator);
    const { code, name } = await addCompany(page);
    await openList(page, '/administration/companies', code);
    await expect(rowWith(page, code)).toBeVisible();
    const href = await rowWith(page, code).getByRole('link', { name: code }).getAttribute('href');

    await page.goto(href as string);
    await expect(dialog(page)).toContainText(name);

    await page.goBack();
    await expect(dialog(page)).toBeHidden();

    await page.goto('/administration/companies?view=999999999');
    await expect(toast(page, /no longer exists|may not open/i)).toBeVisible();
    await expect(page).not.toHaveURL(/view=/);
  });

  test('the list is in the address: search, sort and page survive a reload', async ({ page }) => {
    await signIn(page, USERS.administrator);
    const { code } = await addCompany(page);

    await page.goto('/administration/companies');
    await page.getByRole('searchbox', { name: 'Search companies' }).fill(code);
    await expect(page).toHaveURL(new RegExp(`q=${code}`));
    await expect(rowWith(page, code)).toHaveCount(1);

    await page.reload();
    await expect(page.getByRole('searchbox', { name: 'Search companies' })).toHaveValue(code);
    await expect(rowWith(page, code)).toHaveCount(1);
  });
});

test.describe('Roles', () => {
  test('an administrator adds, changes, switches off and deletes a role, and cannot touch the system role', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await page.goto('/administration/roles');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Roles');

    const code = unique('e2e').toLowerCase().replace(/[^a-z0-9-]/g, '-');
    await page.getByRole('button', { name: 'Add role' }).first().click();
    await fill(page, { Code: code, Name: `Role ${code}`, Description: 'Made by an end-to-end test.' });
    await save(page);
    await expect(toast(page, 'Role added.')).toBeVisible();
    await expect(rowWith(page, `Role ${code}`)).toContainText('Active');

    await rowAction(page, rowWith(page, `Role ${code}`), 'Edit');
    await expect(field(page, 'Code')).toBeDisabled();
    await field(page, 'Name').fill(`Role ${code} renamed`);
    await save(page);
    await expect(rowWith(page, `Role ${code} renamed`)).toBeVisible();

    await rowAction(page, rowWith(page, code), 'Deactivate');
    await confirm(page, 'Deactivate');
    await expect(rowWith(page, code)).toContainText('Inactive');

    await rowAction(page, rowWith(page, code), 'Delete');
    await confirm(page, 'Delete');
    await expect(toast(page, /deleted/)).toBeVisible();
    await expect(rowWith(page, code)).toHaveCount(0);

    // The role the platform relies on can be looked at and nothing else.
    await openList(page, '/administration/roles', 'system-administrator');
    const system = rowWith(page, 'System Administrator');
    await expect(system).toContainText('System role');
    await expect(system.getByRole('button', { name: /^Edit,/ })).toHaveCount(0);
    await expect(system.getByRole('button', { name: /^More actions/ })).toHaveCount(0);
  });
});

test.describe('Branches', () => {
  test.describe.configure({ timeout: 120_000 });

  test('an administrator adds a branch to the company in the header, changes it, switches it off, deletes it and restores it', async ({ page }) => {
    await signIn(page, USERS.administrator);
    const { company, branch, code } = await addCompanyWithBranch(page, 'BR');

    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Branches');
    await expect(page.getByText(`The branches of ${company}.`)).toBeVisible();
    await openList(page, '/administration/branches', `${code}-B1`);
    const row = rowWith(page, `${code}-B1`);
    await expect(row).toContainText(branch);
    await expect(row).toContainText('Active');

    await rowAction(page, row, 'Edit');
    await expect(field(page, 'Code')).toHaveValue(`${code}-B1`);
    await field(page, 'Name').fill(`${branch} North`);
    await save(page);
    await expect(toast(page, 'Branch saved.')).toBeVisible();
    await expect(rowWith(page, `${code}-B1`)).toContainText(`${branch} North`);

    await rowAction(page, rowWith(page, `${code}-B1`), 'Deactivate');
    await confirm(page, 'Deactivate');
    await expect(rowWith(page, `${code}-B1`)).toContainText('Inactive');

    await rowAction(page, rowWith(page, `${code}-B1`), 'Delete');
    await confirm(page, 'Delete');
    await expect(toast(page, /deleted/)).toBeVisible();
    await expect(rowWith(page, `${code}-B1`)).toHaveCount(0);

    await page.goto(`/administration/branches?status=deleted&q=${code}`);
    await rowAction(page, rowWith(page, `${code}-B1`), 'Restore');
    await expect(toast(page, /restored/)).toBeVisible();
  });
});

test.describe('Users', () => {
  test('an administrator adds a person, looks at them, changes their name, resets their password, switches them off, deletes and restores them', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await page.goto('/administration/users');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Users');

    const username = unique('e2e-user').toLowerCase();
    await page.getByRole('button', { name: 'Add user' }).first().click();
    await fill(page, { Username: username, 'Display name': 'Pat Person', Email: `${username}@example.test` });
    await field(page, 'First password').fill(`${username}-First-1`);
    await save(page);
    await expect(toast(page, /User added/)).toBeVisible();
    await openList(page, '/administration/users', username);
    await expect(rowWith(page, username)).toContainText('Pat Person');

    await rowWith(page, username).getByRole('link', { name: 'Pat Person' }).click();
    await expect(page).toHaveURL(/[?&]view=\d+/);
    await expect(dialog(page).getByRole('tab', { name: 'Profile' })).toBeVisible();
    await expect(dialog(page).getByRole('tab', { name: 'Roles and access' })).toBeVisible();
    await dialog(page).getByRole('button', { name: 'Edit' }).click();
    await expect(field(page, 'Username')).toBeDisabled();
    await field(page, 'Display name').fill('Patricia Person');
    await save(page);
    await expect(toast(page, 'User saved.')).toBeVisible();
    await expect(rowWith(page, username)).toContainText('Patricia Person');

    await rowAction(page, rowWith(page, username), 'Reset password');
    await field(page, 'New password').fill(`${username}-Second-2`);
    await save(page);
    await expect(toast(page, 'Password reset.')).toBeVisible();

    await rowAction(page, rowWith(page, username), 'Deactivate');
    await confirm(page, 'Deactivate');
    await expect(rowWith(page, username)).toContainText('Inactive');

    await rowAction(page, rowWith(page, username), 'Delete');
    await confirm(page, 'Delete');
    await expect(toast(page, /deleted/)).toBeVisible();
    await expect(rowWith(page, username)).toHaveCount(0);

    await page.goto(`/administration/users?status=deleted&q=${username}`);
    await rowAction(page, rowWith(page, username), 'Restore');
    await expect(toast(page, /restored/)).toBeVisible();
  });

  test('a username that is taken is refused beside the username', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await page.goto('/administration/users');

    await page.getByRole('button', { name: 'Add user' }).first().click();
    await fill(page, { Username: USERS.member.username, 'Display name': 'Someone Else' });
    await field(page, 'First password').fill('a perfectly good first password');
    await dialog(page).getByRole('button', { name: 'Save', exact: true }).click();

    await expect(dialog(page)).toContainText(/already/i);
    await expect(dialog(page)).toBeVisible();
    await dialog(page).getByRole('button', { name: 'Cancel' }).click();
  });

  test('the list finds a person by username, and says whether they can sign in in words', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await page.goto(`/administration/users?q=${USERS.member.username}`);

    const row = rowWith(page, USERS.member.username);
    await expect(row).toContainText(USERS.member.displayName);
    await expect(row).toContainText('Active');
  });
});
