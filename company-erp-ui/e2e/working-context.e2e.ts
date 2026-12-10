import { expect, test } from '@playwright/test';
import { field, signIn, signOut } from './support/app';
import { addCompany, addCompanyWithBranch, branchSelect, companySelect, dialog, fill, openList, rowAction, rowWith, save, toast, unique, workIn } from './support/administration';
import { USERS, testPassword } from './support/users';

// The company a person works in, the branch, and what the server does with a company or branch they were not given.
// Companies reach Identity (and so the header) a few seconds after they are added, so these tests wait for them to show up.

test.describe('The working context', () => {
  // Two companies and their branches are added through the screens, and each reaches the header only after it has travelled to Identity and back.
  test.describe.configure({ timeout: 150_000 });

  test('the header offers the companies that were added, each tab keeps its own choice, and signing in again starts where the person left off', async ({ page, context }) => {
    await signIn(page, USERS.administrator);
    const first = await addCompanyWithBranch(page, 'WC1');
    const second = await addCompanyWithBranch(page, 'WC2');

    // This tab works in the second company, and still does after a reload (a tab remembers its own choice).
    await workIn(page, second.company);
    await page.reload();
    await expect(companySelect(page)).toContainText(second.company);

    // A second tab starts from what the server remembers, and can work somewhere else without moving this one.
    const other = await context.newPage();
    await other.goto('/');
    await expect(companySelect(other)).toContainText(second.company);
    await workIn(other, first.company);
    await other.reload();
    await expect(companySelect(other)).toContainText(first.company);
    await page.reload();
    await expect(companySelect(page)).toContainText(second.company);
    await other.close();

    // Signing out and in again starts where the person last worked.
    await signOut(page);
    await signIn(page, USERS.administrator);
    await expect(companySelect(page)).toContainText(/^Company WC[12]/);
  });

  test('the branch list shows the branches of the company in the header and nothing of another company', async ({ page }) => {
    await signIn(page, USERS.administrator);
    const first = await addCompanyWithBranch(page, 'WB1');
    const second = await addCompanyWithBranch(page, 'WB2');

    await page.goto('/administration/branches');
    await expect(page.getByText(`The branches of ${second.company}.`)).toBeVisible();
    await expect(rowWith(page, second.branch)).toBeVisible();
    await expect(rowWith(page, first.branch)).toHaveCount(0);

    await workIn(page, first.company);
    await expect(page.getByText(`The branches of ${first.company}.`)).toBeVisible();
    await expect(rowWith(page, first.branch)).toBeVisible();
    await expect(rowWith(page, second.branch)).toHaveCount(0);
  });

  test('a person who has been given no company is told so, and the branch screen offers to choose one', async ({ page }) => {
    await signIn(page, USERS.scoped);

    await expect(page.getByRole('group', { name: 'Working context' })).toContainText('No company yet');
    await page.goto('/administration/branches');
    await expect(page.getByText('Choose a company first')).toBeVisible();
    await page.getByRole('button', { name: 'Choose a company' }).click();
    await expect(dialog(page)).toContainText('Where are you working?');
    await dialog(page).getByRole('button', { name: 'Not now' }).click();
    await expect(dialog(page)).toBeHidden();
  });

  test('a person who adds a company of their own is given it, and finds it in the header a moment later', async ({ page }) => {
    await signIn(page, USERS.creator);
    const { name } = await addCompany(page, 'CR');

    // Identity hears of the company and gives its creator access to it: the header offers it as soon as that has happened.
    await workIn(page, name);
    await page.goto('/administration/branches');
    await expect(page.getByText(`The branches of ${name}.`)).toBeVisible();
  });

  test('a company the person was not given is refused by the server, whatever the browser sends', async ({ page }) => {
    // The access token lives in memory only, so the only way to hold one is to read it off the requests the application itself makes.
    let authorization: string | undefined;
    page.on('request', (request) => {
      const header = request.headers()['authorization'];
      if (header && request.url().includes('/api/v1/')) {
        authorization = header;
      }
    });
    await signIn(page, USERS.administrator);
    await addCompanyWithBranch(page, 'WF');
    expect(authorization).toBeTruthy();

    const call = (headers: Record<string, string>) => page.request.get('/api/v1/administration/branches', { headers: { authorization: authorization!, ...headers } });

    const foreign = await call({ 'X-Company-Id': '999999999' });
    expect(foreign.status()).toBe(403);
    expect((await foreign.json()).code).toBe('context.company_not_authorized');

    const malformed = await call({ 'X-Company-Id': 'abc' });
    expect(malformed.status()).toBe(400);
    expect((await malformed.json()).code).toBe('context.malformed');

    const missing = await call({});
    expect(missing.status()).toBe(400);
    expect((await missing.json()).code).toBe('context.company_required');
  });
});

test.describe('Users: giving a person a company', () => {
  test.describe.configure({ timeout: 150_000 });

  test('an administrator adds a person, gives them a role and a company, and they start in that company', async ({ page, browser }) => {
    await signIn(page, USERS.administrator);
    const { company } = await addCompanyWithBranch(page, 'WU');

    // Add the person, who has to choose their own password at the first sign-in.
    const username = unique('e2e-person').toLowerCase();
    const firstPassword = `${testPassword()}-first`;
    await page.goto('/administration/users');
    await page.getByRole('button', { name: 'Add user' }).first().click();
    await fill(page, { Username: username, 'Display name': 'Pat Person' });
    await field(page, 'First password').fill(firstPassword);
    await save(page);
    await expect(toast(page, /User added/)).toBeVisible();
    await openList(page, '/administration/users', username);

    // Give them the system-administrator role and the company, with every branch of it.
    await rowAction(page, rowWith(page, username), 'Roles and access');
    await expect(dialog(page).getByRole('tab', { name: 'Roles and access' })).toHaveAttribute('aria-selected', 'true');
    await dialog(page).getByRole('combobox', { name: /^Roles/ }).click();
    await page.getByRole('option', { name: /System Administrator/i }).click();
    await page.keyboard.press('Escape');
    const group = dialog(page).getByRole('group', { name: company });
    await expect(group).toBeVisible();
    await group.getByRole('checkbox').check();
    await group.getByRole('radio', { name: 'All branches' }).click();
    await dialog(page).getByRole('button', { name: 'Save', exact: true }).click();
    await expect(dialog(page)).toBeHidden();
    await expect(toast(page, 'User saved.')).toBeVisible();

    // They sign in elsewhere: first they choose their own password, then they are working in the company they were given.
    const context = await browser.newContext({ ignoreHTTPSErrors: true });
    const person = await context.newPage();
    await person.goto('/login');
    await field(person, 'Username or email').fill(username);
    await field(person, 'Password').fill(firstPassword);
    await person.getByRole('button', { name: 'Sign in' }).click();
    await expect(person).toHaveURL(/\/change-password/);
    const chosen = `${testPassword()}-chosen`;
    await field(person, 'Current password').fill(firstPassword);
    await field(person, 'New password').fill(chosen);
    await field(person, 'Confirm new password').fill(chosen);
    await person.getByRole('button', { name: 'Change password' }).click();
    await expect(companySelect(person)).toContainText(company, { timeout: 30_000 });
    await expect(branchSelect(person)).toBeVisible();
    await context.close();
  });

  test('a person cannot switch off or delete themselves', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await page.goto('/administration/users');

    const me = rowWith(page, USERS.administrator.username);
    await me.getByRole('button', { name: /^More actions/ }).click();
    await expect(page.getByRole('menuitem', { name: /^Delete/ })).toBeDisabled();
    await expect(page.getByRole('menuitem', { name: /^Deactivate/ })).toBeDisabled();
    await page.keyboard.press('Escape');
  });
});
