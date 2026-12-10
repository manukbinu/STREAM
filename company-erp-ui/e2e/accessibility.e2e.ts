import { expect, test } from '@playwright/test';
import { followTheDevice, signIn } from './support/app';
import { rowAction, rowWith } from './support/administration';
import { violations } from './support/axe';
import { USERS } from './support/users';

const THEMES = ['light', 'dark'] as const;

test.describe('no accessibility violations, with colour contrast', () => {
  for (const theme of THEMES) {
    test(`the sign-in page, ${theme}`, async ({ page }) => {
      // The card fades in; axe would measure half-transparent text. Animation is asked to be instant, as some people ask the browser to.
      await page.emulateMedia({ colorScheme: theme, reducedMotion: 'reduce' });
      await followTheDevice(page);
      await page.goto('/login');
      await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible();
      await expect(page.locator('html')).toHaveAttribute('data-theme', theme);
      expect(await violations(page)).toEqual([]);

      // With its messages showing.
      await page.getByRole('button', { name: 'Sign in' }).click();
      await expect(page.getByText('Username or email is required')).toBeVisible();
      expect(await violations(page)).toEqual([]);
    });

    test(`the signed-in application, ${theme}`, async ({ page }) => {
      await page.emulateMedia({ colorScheme: theme, reducedMotion: 'reduce' });
      await followTheDevice(page);
      await signIn(page, USERS.administrator);
      await expect(page.locator('html')).toHaveAttribute('data-theme', theme);

      for (const path of ['/', '/settings/theme', '/settings/typography', '/settings/navbar', '/settings/sidebar', '/settings/layout', '/settings/login-page', '/settings/organization-defaults', '/administration/companies', '/administration/branches', '/administration/users', '/administration/roles', '/administration/financial-years', '/administration/financial-periods', '/administration/activity-log', '/nowhere']) {
        await page.goto(path);
        await expect(page.getByRole('main')).toBeVisible();
        expect(await violations(page), path).toEqual([]);
      }
    });
  }

  test('a record open in the modal, to add and to look at', async ({ page }) => {
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await signIn(page, USERS.administrator);
    await page.goto('/administration/companies');
    await page.getByRole('button', { name: 'Add company' }).first().click();
    await expect(page.getByRole('dialog')).toBeVisible();

    // The modal is a layer over the page: what is behind it is inert, so the rule about landmarks cannot apply to the dialog on its own.
    expect(await violations(page, { ignore: ['region'] })).toEqual([]);

    await page.keyboard.press('Escape');
    await expect(page.getByRole('dialog')).toBeHidden();
    await page.goto('/administration/roles');
    await page.getByRole('row').nth(1).getByRole('link').first().click();
    await expect(page.getByRole('dialog')).toBeVisible();
    expect(await violations(page, { ignore: ['region'] })).toEqual([]);
  });

  test('the permission matrix of a role, a person\'s own rules and what they may do', async ({ page }) => {
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await signIn(page, USERS.administrator);

    await page.goto('/administration/roles?q=system');
    await rowAction(page, rowWith(page, 'System Administrator'), 'Permissions');
    await expect(page.getByRole('treegrid')).toBeVisible();
    expect(await violations(page, { ignore: ['region'] })).toEqual([]);
    await page.keyboard.press('Escape');
    await expect(page.getByRole('dialog')).toBeHidden();

    await page.goto(`/administration/users?q=${USERS.member.username}`);
    await rowAction(page, rowWith(page, USERS.member.username), 'Roles and access');
    await expect(page.getByRole('dialog').getByRole('combobox', { name: /^Roles/ })).toBeVisible();
    expect(await violations(page, { ignore: ['region'] })).toEqual([]);
    await page.getByRole('dialog').getByRole('tab', { name: 'Permissions' }).click();
    await expect(page.getByRole('dialog').getByRole('button', { name: /^Add rule/ })).toBeVisible();
    expect(await violations(page, { ignore: ['region'] })).toEqual([]);
  });

  test('the drawer menu on a phone', async ({ page }) => {
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await page.setViewportSize({ width: 390, height: 844 });
    await signIn(page, USERS.administrator);
    await page.getByRole('button', { name: 'Open menu' }).click();
    await expect(page.getByRole('navigation', { name: 'Main menu' })).toBeVisible();

    expect(await violations(page)).toEqual([]);
  });

  test('the account menu, open', async ({ page }) => {
    // Panels fade in; axe would measure a half-transparent panel, so the animation is asked to be instant, as some people ask the browser to.
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await signIn(page, USERS.member);
    await page.getByRole('button', { name: 'Account menu' }).click();
    await expect(page.getByRole('menu')).toBeVisible();

    // A popup is drawn outside the page's landmarks, so the rule that asks for them cannot apply to it.
    expect(await violations(page, { ignore: ['region'] })).toEqual([]);
  });
});
