import { expect, test, type Page } from '@playwright/test';
import { mainMenu, menuSection, openMenuGroup, signIn } from './support/app';
import { violations } from './support/axe';
import { USERS } from './support/users';

// The modules (Administration, Settings) and the sections of a module (Basic, Activity, Report, Settings of Administration) are buttons that open
// and close what is under them, as Financial Management does.

/** A section of Administration, or a menu in one (Financial Management). */
const group = (page: Page, name: string) => menuSection(page, 'Administration', name);
/** A module's heading. Settings is also the name of a section of Administration, which comes before the module in the menu. */
const heading = (page: Page, name: string) => mainMenu(page).getByRole('button', { name, exact: true }).last();
const link = (page: Page, name: string) => mainMenu(page).getByRole('link', { name, exact: true });

test.describe('the modules and sections of the main menu open and close', () => {
  test('each module starts open, and closes and opens the group under it without touching the other', async ({ page }) => {
    await signIn(page, USERS.administrator);

    await expect(heading(page, 'Administration')).toHaveAttribute('aria-expanded', 'true');
    await expect(heading(page, 'Settings')).toHaveAttribute('aria-expanded', 'true');
    await expect(group(page, 'Basic')).toBeVisible();
    await expect(link(page, 'Typography')).toBeVisible();

    await heading(page, 'Settings').click();
    await expect(heading(page, 'Settings')).toHaveAttribute('aria-expanded', 'false');
    await expect(link(page, 'Typography')).toBeHidden();
    await expect(group(page, 'Basic')).toBeVisible();

    await heading(page, 'Administration').click();
    await expect(group(page, 'Basic')).toBeHidden();
    await expect(group(page, 'Activity')).toBeHidden();

    await heading(page, 'Administration').click();
    await expect(group(page, 'Basic')).toBeVisible();
    await heading(page, 'Settings').click();
    await expect(link(page, 'Typography')).toBeVisible();
  });

  test('Administration shows its four sections closed, and each opens and closes on its own', async ({ page }) => {
    await signIn(page, USERS.administrator);

    for (const name of ['Basic', 'Activity', 'Report', 'Settings']) {
      await expect(group(page, name)).toHaveAttribute('aria-expanded', 'false');
    }
    await expect(link(page, 'Company')).toBeHidden();

    await group(page, 'Basic').click();
    for (const name of ['Company', 'Branch', 'User', 'Role']) {
      await expect(link(page, name)).toBeVisible();
    }
    await expect(group(page, 'Financial Management')).toBeVisible();
    await expect(link(page, 'Activity Log')).toBeHidden();

    // Opening another does not close it: they are not one accordion of which only a single part is open.
    await group(page, 'Activity').click();
    await expect(link(page, 'Activity Log')).toBeVisible();
    await expect(link(page, 'Company')).toBeVisible();

    await group(page, 'Basic').click();
    await expect(link(page, 'Company')).toBeHidden();
    await expect(link(page, 'Activity Log')).toBeVisible();
    await expect(group(page, 'Basic')).toHaveAttribute('aria-expanded', 'false');
  });

  test('what was open inside a module is as it was when the module is closed and opened again', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await group(page, 'Basic').click();
    await expect(link(page, 'Company')).toBeVisible();

    await heading(page, 'Administration').click();
    await expect(link(page, 'Company')).toBeHidden();
    await heading(page, 'Administration').click();

    await expect(link(page, 'Company')).toBeVisible();
    await expect(group(page, 'Activity')).toHaveAttribute('aria-expanded', 'false');
  });

  test('a section the client has not defined yet opens onto "To be defined"', async ({ page }) => {
    await signIn(page, USERS.administrator);
    const notes = mainMenu(page).getByText('To be defined');

    await expect(group(page, 'Report')).toBeVisible();
    await expect(notes.first()).toBeHidden();

    await group(page, 'Report').click();
    await expect(notes.first()).toBeVisible();
    await expect(notes.last()).toBeHidden(); // Settings, the next one, is still closed

    await group(page, 'Settings').click();
    await expect(notes.last()).toBeVisible();
  });

  test('the section a page is in is open when the page is reached, and says where they are when it is closed', async ({ page }) => {
    await signIn(page, USERS.administrator);

    await page.goto('/administration/users');
    await expect(group(page, 'Basic')).toHaveAttribute('aria-expanded', 'true');
    await expect(group(page, 'Activity')).toHaveAttribute('aria-expanded', 'false');
    await expect(link(page, 'User')).toHaveAttribute('aria-current', 'page');

    await group(page, 'Basic').click();
    await expect(group(page, 'Basic')).toHaveAttribute('aria-expanded', 'false');
    await expect(group(page, 'Basic')).toHaveAttribute('data-holds-current', '');
    await expect(group(page, 'Activity')).not.toHaveAttribute('data-holds-current', '');

    // A module that is closed with the page in it says so as well, and is open again at the next page in it.
    await heading(page, 'Administration').click();
    await expect(heading(page, 'Administration')).toHaveAttribute('data-holds-current', '');
    await page.goto('/administration/roles');
    await expect(heading(page, 'Administration')).toHaveAttribute('aria-expanded', 'true');
    await expect(link(page, 'Role')).toHaveAttribute('aria-current', 'page');
  });

  test('Financial Management, which is inside Basic, opens along with it for a page of its own', async ({ page }) => {
    await signIn(page, USERS.administrator);

    await page.goto('/administration/financial-periods');

    await expect(group(page, 'Basic')).toHaveAttribute('aria-expanded', 'true');
    await expect(group(page, 'Financial Management')).toHaveAttribute('aria-expanded', 'true');
    await expect(link(page, 'Financial Period')).toHaveAttribute('aria-current', 'page');
    await expect(link(page, 'Financial Year')).toBeVisible();
  });

  test('the keyboard opens and closes a module or a section with Right and Left, and goes into it and out of it', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await expect(group(page, 'Basic')).toBeVisible();

    await group(page, 'Basic').focus();
    await page.keyboard.press('ArrowRight');
    await expect(group(page, 'Basic')).toHaveAttribute('aria-expanded', 'true');

    await page.keyboard.press('ArrowRight');
    await expect(link(page, 'Company')).toBeFocused();

    await page.keyboard.press('ArrowLeft');
    await expect(group(page, 'Basic')).toBeFocused();

    await page.keyboard.press('ArrowLeft'); // the section is open: closed
    await expect(group(page, 'Basic')).toHaveAttribute('aria-expanded', 'false');

    await page.keyboard.press('ArrowLeft'); // closed: out of it, to the module
    await expect(heading(page, 'Administration')).toBeFocused();

    await page.keyboard.press('ArrowLeft'); // the module is open: closed
    await expect(heading(page, 'Administration')).toHaveAttribute('aria-expanded', 'false');
    await expect(group(page, 'Basic')).toBeHidden();
  });

  test('in the drawer of a phone a section opens like anywhere else, and following a page in it closes the drawer', async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await signIn(page, USERS.administrator);

    await page.getByRole('button', { name: 'Open menu' }).click();
    await openMenuGroup(page, 'Basic');
    await link(page, 'Company').click();

    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Companies');
    await expect(mainMenu(page)).toBeHidden();
  });

  for (const theme of ['light', 'dark'] as const) {
    test(`with every module and section open the application has no accessibility violations, ${theme}`, async ({ page }) => {
      await page.emulateMedia({ colorScheme: theme, reducedMotion: 'reduce' });
      await signIn(page, USERS.administrator);

      for (const name of ['Basic', 'Financial Management', 'Activity', 'Report', 'Settings']) {
        await openMenuGroup(page, name, 'Administration');
      }

      expect(await violations(page)).toEqual([]);
    });
  }
});
