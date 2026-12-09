import { expect, test } from '@playwright/test';
import { signIn } from './support/app';
import { violations } from './support/axe';
import { USERS } from './support/users';

const THEMES = ['light', 'dark'] as const;

test.describe('no accessibility violations, with colour contrast', () => {
  for (const theme of THEMES) {
    test(`the sign-in page, ${theme}`, async ({ page }) => {
      // The card fades in; axe would measure half-transparent text. Animation is asked to be instant, as some people ask the browser to.
      await page.emulateMedia({ colorScheme: theme, reducedMotion: 'reduce' });
      await page.goto('/login');
      await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible();
      expect(await violations(page)).toEqual([]);

      // With its messages showing.
      await page.getByRole('button', { name: 'Sign in' }).click();
      await expect(page.getByText('Username or email is required')).toBeVisible();
      expect(await violations(page)).toEqual([]);
    });

    test(`the signed-in application, ${theme}`, async ({ page }) => {
      await page.emulateMedia({ colorScheme: theme, reducedMotion: 'reduce' });
      await signIn(page, USERS.administrator);

      for (const path of ['/', '/settings/theme', '/settings/typography', '/administration/companies', '/nowhere']) {
        await page.goto(path);
        await expect(page.getByRole('main')).toBeVisible();
        expect(await violations(page), path).toEqual([]);
      }
    });
  }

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
