import { expect, type Browser, type Locator, type Page } from '@playwright/test';
import { field } from './app';
import { testPassword } from './users';

/** A code or name that no other run has used, so a test never meets what a previous run left behind. */
export function unique(prefix: string): string {
  return `${prefix}-${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`.slice(0, 28);
}

/** The text a toast shows, found where a screen reader finds it. */
export const toast = (page: Page, text: string | RegExp): Locator => page.getByRole('region', { name: 'Notifications' }).getByText(text);

/** The row of a list that holds `text`. */
export const rowWith = (page: Page, text: string | RegExp): Locator => page.getByRole('row').filter({ hasText: text });

/** Opens a list with its search filled in, so that what a test has just made is on the first page however long the list has become. */
export async function openList(page: Page, path: string, search: string): Promise<void> {
  await page.goto(`${path}?q=${encodeURIComponent(search)}`);
}

/** The modal that is open over the page. */
export const dialog = (page: Page): Locator => page.getByRole('dialog');

/** Presses a row's action: one of the buttons, or one in the "More actions" menu. */
export async function rowAction(page: Page, row: Locator, action: string): Promise<void> {
  // The list may still be loading: look for the buttons only once the row is there.
  await expect(row.first()).toBeVisible();
  const button = row.getByRole('button', { name: new RegExp(`^${action},`) });
  if (await button.count()) {
    await button.first().click();
    return;
  }
  await row.getByRole('button', { name: /^More actions/ }).click();
  await page.getByRole('menuitem', { name: new RegExp(`^${action}`) }).click();
}

/** Answers the question a screen asks before it does something that changes what people can do. */
export async function confirm(page: Page, answer: string): Promise<void> {
  await page.getByRole('alertdialog').getByRole('button', { name: answer }).click();
}

/** Fills the fields of a form in a modal, by label, and leaves what is not named as it is. */
export async function fill(page: Page, values: Record<string, string>): Promise<void> {
  for (const [label, value] of Object.entries(values)) {
    await field(page, label).fill(value);
  }
}

/** Presses Save in the open modal and waits for the modal to go. */
export async function save(page: Page): Promise<void> {
  await dialog(page).getByRole('button', { name: 'Save', exact: true }).click();
  await expect(dialog(page)).toBeHidden();
}

/** Chooses an option of a select (a combobox) by its label. */
export async function choose(page: Page, label: string, option: string | RegExp): Promise<void> {
  await dialog(page).or(page.locator('main')).getByRole('combobox', { name: new RegExp(`^${label}`) }).first().click();
  await page.getByRole('option', { name: option }).first().click();
}

/** The company select of the header. */
export const companySelect = (page: Page): Locator => page.getByRole('combobox', { name: 'Company' });

/** The branch select of the header. */
export const branchSelect = (page: Page): Locator => page.getByRole('combobox', { name: 'Branch' });

/**
 * Chooses a company in the header. A company that was only just added reaches the header after it has travelled to Identity and back, so this waits for
 * it. The header shows the choice at once; it is kept (for this tab, and for the next sign-in) when the server has answered, so that is what is waited for.
 */
export async function workIn(page: Page, company: string): Promise<void> {
  const isShown = async () => (await companySelect(page).innerText()).includes(company);
  const kept = () => page.evaluate(() => (JSON.parse(sessionStorage.getItem('erp.context') ?? '{}') as { companyId?: number | null }).companyId ?? null);
  if (await isShown()) {
    return;
  }
  let before: number | null | undefined;
  await expect(async () => {
    // A click that comes at the last moment chooses the company although it is told as one that timed out, and choosing it a second time asks the server nothing.
    if (!(await isShown())) {
      const option = page.getByRole('option', { name: new RegExp(company) });
      await companySelect(page).click();
      await expect(option).toBeVisible({ timeout: 1_500 });
      before = await kept();
      await option.click({ timeout: 1_500 });
    }
    await expect.poll(kept).not.toBe(before);
  }).toPass({ timeout: 30_000, intervals: [1_000, 2_000, 3_000] });
  await expect(companySelect(page)).toContainText(company);
}

/**
 * Waits until the page works in `branch`, the only one of its company, which is therefore chosen without asking. One that was only just added reaches the header a few seconds later, as a company does.
 */
export async function workInOnlyBranch(page: Page, branch: string): Promise<void> {
  await expect(async () => {
    await page.reload();
    await expect(page.getByRole('group', { name: 'Working context' })).toContainText(branch, { timeout: 3_000 });
  }).toPass({ timeout: 40_000 });
  await expect.poll(() => page.evaluate(() => (JSON.parse(sessionStorage.getItem('erp.context') ?? '{}') as { branchId?: number | null }).branchId ?? null)).not.toBeNull();
}

/** Adds a company through its screen, as a person does, and returns what it was given. */
export async function addCompany(page: Page, prefix = 'E2E'): Promise<{ code: string; name: string }> {
  const code = unique(prefix);
  const name = `Company ${code}`;
  await page.goto('/administration/companies');
  await page.getByRole('button', { name: 'Add company' }).first().click();
  await fill(page, { Code: code, Name: name, Email: 'office@example.test' });
  await save(page);
  await expect(toast(page, 'Company added.')).toBeVisible();
  return { code, name };
}

/** Adds a branch to the company the person is working in, through its screen, and returns what it was given. */
export async function addBranch(page: Page, code: string, name: string): Promise<void> {
  await page.goto('/administration/branches');
  await page.getByRole('button', { name: 'Add branch' }).first().click();
  await fill(page, { Code: code, Name: name });
  await save(page);
  await expect(toast(page, 'Branch added.')).toBeVisible();
}

/** Adds a company and, in it, a branch, and leaves the person working in that company. */
export async function addCompanyWithBranch(page: Page, prefix: string): Promise<{ company: string; branch: string; code: string }> {
  const { code, name: company } = await addCompany(page, prefix);
  await workIn(page, company);
  const branch = `Branch ${code}`;
  await addBranch(page, `${code}-B1`, branch);
  return { company, branch, code };
}

/** Adds a person through the Users screen with a first password they must replace, and returns who they are. */
export async function addPerson(page: Page, prefix = 'e2e-person'): Promise<{ username: string; displayName: string; firstPassword: string }> {
  const username = unique(prefix).toLowerCase();
  const displayName = `Person ${username.slice(-6)}`;
  const firstPassword = `${testPassword()}-first`;
  await page.goto('/administration/users');
  await page.getByRole('button', { name: 'Add user' }).first().click();
  await fill(page, { Username: username, 'Display name': displayName });
  await field(page, 'First password').fill(firstPassword);
  await save(page);
  await expect(toast(page, /User added/)).toBeVisible();
  return { username, displayName, firstPassword };
}

/** Signs a person in in a browser of their own, as they would at their first visit: they choose their own password, then see the application. */
export async function signInAsNewPerson(browser: Browser, person: { username: string; firstPassword: string }): Promise<{ page: Page; close: () => Promise<void> }> {
  const context = await browser.newContext({ ignoreHTTPSErrors: true, locale: 'en-GB', timezoneId: 'UTC' });
  const page = await context.newPage();
  await page.goto('/login');
  await field(page, 'Username or email').fill(person.username);
  await field(page, 'Password').fill(person.firstPassword);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/change-password/);
  const chosen = `${testPassword()}-chosen`;
  await field(page, 'Current password').fill(person.firstPassword);
  await field(page, 'New password').fill(chosen);
  await field(page, 'Confirm new password').fill(chosen);
  await page.getByRole('button', { name: 'Change password' }).click();
  await expect(page.getByRole('navigation', { name: 'Main menu' })).toBeVisible({ timeout: 30_000 });
  return { page, close: () => context.close() };
}
