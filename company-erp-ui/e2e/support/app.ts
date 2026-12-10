import { expect, type Locator, type Page } from '@playwright/test';
import { testPassword, type TestUser } from './users';

/**
 * A form field, found by the words of its label. The label of a required field also says "required" (to a screen reader) and has the
 * asterisk, so the match is on how the label begins and not on all of it.
 */
export const field = (page: Page, label: string): Locator => page.getByLabel(new RegExp(`^${label.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}\\b`));

/** Fills in the sign-in page and submits it, as a person would. It does not wait for what follows. */
export async function submitSignIn(page: Page, user: Pick<TestUser, 'username'>, options: { password?: string; remember?: boolean } = {}): Promise<void> {
  await field(page, 'Username or email').fill(user.username);
  await field(page, 'Password').fill(options.password ?? testPassword());
  if (options.remember) {
    await field(page, 'Remember me').check();
  }
  await page.getByRole('button', { name: 'Sign in' }).click();
}

/**
 * Makes the page follow the browser's own light or dark preference, as it does for a person who chose "Match my device": the application is light until
 * somebody chooses otherwise. Nothing is saved: what the server says about the appearance is changed on its way to the page.
 */
export async function followTheDevice(page: Page): Promise<void> {
  await page.addInitScript(() => window.localStorage.setItem('erp.appearance', JSON.stringify({ version: 1, mode: 'system' })));
  await page.route('**/api/v1/settings/appearance', async (route) => {
    const response = await route.fetch();
    if (route.request().method() !== 'GET' || !response.ok()) {
      return route.fulfill({ response });
    }
    const body = await response.json();
    await route.fulfill({ response, json: { ...body, values: { ...body.values, 'appearance.mode': 'system' } } });
  });
}

/** Opens the sign-in page, signs `user` in, and waits until the application has shown them the page they were sent to. */
export async function signIn(page: Page, user: Pick<TestUser, 'username'>, options: { password?: string; remember?: boolean; landsOn?: RegExp | string } = {}): Promise<void> {
  await page.goto('/login');
  await submitSignIn(page, user, options);
  await expect(page).toHaveURL(options.landsOn ?? /\/$/);
}

/** The main menu, found the way a screen reader user finds it: by its landmark. */
export const mainMenu = (page: Page): Locator => page.getByRole('navigation', { name: 'Main menu' });

/**
 * A section of a module of the main menu, found by its module's name: the sections of Administration are Basic, Activity, Report and Settings,
 * and Settings is also the name of a module, so the name alone is not enough to find one. (A module's own list is named by its heading.)
 */
export const menuSection = (page: Page, module: string, name: string): Locator => mainMenu(page).getByRole('list', { name: module, exact: true }).getByRole('button', { name, exact: true });

/**
 * Opens a section or a menu of the main menu that holds other entries ("Basic", "Financial Management"), when it is closed. They open and
 * close like an accordion: the one that holds the page a person is on is open, and the others are closed until they press them, so a link inside
 * one is not there to be found (and a check that it is missing says nothing) until it is opened. `module` names the module it is in, for a name
 * that more than one entry has ("Settings").
 */
export async function openMenuGroup(page: Page, name: string, module?: string): Promise<void> {
  const group = module === undefined ? mainMenu(page).getByRole('button', { name, exact: true }) : menuSection(page, module, name);
  await expect(group).toBeVisible();
  if ((await group.getAttribute('aria-expanded')) === 'false') {
    await group.click();
  }
  await expect(group).toHaveAttribute('aria-expanded', 'true');
}

/** Signs out through the last entry of the main menu, and waits for the sign-in page. */
export async function signOut(page: Page): Promise<void> {
  await mainMenu(page).getByRole('button', { name: 'Logout' }).click();
  await expect(page).toHaveURL(/\/login/);
}

/** The text of every interactive entry of the main menu, in order. */
export async function menuEntries(page: Page): Promise<string[]> {
  const entries = await mainMenu(page).locator('a, button').allInnerTexts();
  return entries.map((text) => text.replace(/\s+/g, ' ').trim()).filter((text) => text.length > 0);
}

/** Makes the access token look expired to the next call to `path`: the API answers 401 once, exactly as it does when the ten minutes are up. */
export async function expireTokenOnNextCall(page: Page, path: string): Promise<void> {
  let refused = false;
  await page.route(`**${path}`, async (route) => {
    if (!refused) {
      refused = true;
      await route.fulfill({ status: 401, contentType: 'application/problem+json', body: JSON.stringify({ status: 401, code: 'unauthorized', detail: 'Authentication is required.' }) });
    } else {
      await route.continue();
    }
  });
}
