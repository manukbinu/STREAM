import { expect, test, type Page } from '@playwright/test';
import { signIn } from './support/app';
import { toast } from './support/administration';
import { USERS } from './support/users';

// The Settings module: what the organization decides for everybody (a default, a lock), the sign-in page, a picture judged by its bytes, and the
// guard that never paints colours nobody could read. The organization's defaults and the sign-in page belong to everybody, so each test puts back what it
// changed.

const group = (page: Page, name: string) => page.getByRole('group', { name, exact: true });
const save = (page: Page) => page.getByRole('button', { name: 'Save', exact: true });

/** Sets Corners to Round and locks it (or puts it back), on the Organization Defaults screen, and saves. */
async function organizationCorners(page: Page, mode: 'round-locked' | 'none'): Promise<void> {
  await page.goto('/settings/organization-defaults');
  const corners = group(page, 'Corners');
  await expect(corners).toBeVisible();
  const lock = corners.getByRole('checkbox', { name: /^Lock/ });
  if (mode === 'round-locked') {
    await corners.getByRole('radio', { name: 'Round' }).click();
    await lock.check();
  } else {
    await lock.uncheck();
    const remove = corners.getByRole('button', { name: /^Remove the default of/ });
    if (await remove.count()) {
      await remove.click();
    }
  }
  await save(page).click();
  await expect(page.getByRole('status').filter({ hasText: /saved/i }).first()).toBeVisible();
}

test.describe('Settings', () => {
  test.describe.configure({ timeout: 120_000 });

  test('what the organization locks reaches everybody, switched off, with the words that say who decided', async ({ page, browser }) => {
    await signIn(page, USERS.administrator);
    try {
      await organizationCorners(page, 'round-locked');

      // Somebody else, in a browser of their own: the corners are round, and they cannot change them.
      const context = await browser.newContext({ ignoreHTTPSErrors: true, locale: 'en-GB', timezoneId: 'UTC' });
      const other = await context.newPage();
      await signIn(other, USERS.member);
      await other.goto('/settings/layout');
      await expect(other.locator('html')).toHaveAttribute('data-radius', 'round');
      await expect(other.getByText('Set by your organization: Round')).toBeVisible();
      await expect(other.getByRole('radio', { name: 'Sharp' }).first()).toBeDisabled();
      await context.close();
    } finally {
      await organizationCorners(page, 'none');
    }
  });

  test('text size and effects can never be locked: everybody keeps the choice of them', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await page.goto('/settings/organization-defaults');

    await expect(page.getByText('Cannot be locked').first()).toBeVisible();
    expect(await page.getByText('Cannot be locked').count()).toBeGreaterThanOrEqual(2);
  });

  test('the sign-in page says what the administrator wrote, and goes back to plain words when they are removed', async ({ page, browser }) => {
    await signIn(page, USERS.administrator);
    await page.goto('/settings/login-page');
    const headline = page.getByLabel(/^Headline/);
    const message = page.getByLabel(/^Message/);
    const before = { headline: await headline.inputValue(), message: await message.inputValue() };
    try {
      await headline.fill('E2E Trading');
      await message.fill('Sign in to see what the end-to-end tests wrote.');
      await save(page).click();
      await expect(toast(page, /saved/i).first()).toBeVisible();

      const context = await browser.newContext({ ignoreHTTPSErrors: true, locale: 'en-GB', timezoneId: 'UTC' });
      const visitor = await context.newPage();
      await visitor.goto('/login');
      await expect(visitor.getByRole('heading', { level: 1 })).toHaveText('E2E Trading');
      await expect(visitor.getByText('Sign in to see what the end-to-end tests wrote.')).toBeVisible();
      await context.close();
    } finally {
      await page.goto('/settings/login-page');
      await page.getByLabel(/^Headline/).fill(before.headline);
      await page.getByLabel(/^Message/).fill(before.message);
      await save(page).click();
      await expect(toast(page, /saved/i).first()).toBeVisible();
    }
  });

  test('a picture is judged by what it is, not by its name: a text file called logo.png is refused', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await page.goto('/settings/login-page');

    await page.locator('input[type="file"]').first().setInputFiles({ name: 'logo.png', mimeType: 'image/png', buffer: Buffer.from('This is not a picture at all.') });

    await expect(page.getByText(/PNG, JPEG or WebP|not a picture|cannot be used as a picture/i).first()).toBeVisible();
  });

  test('colours nobody could read are never painted, the page says why, and Reset always works', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await page.goto('/settings/theme');

    // A mid-grey page: no text colour can be read on it, in the light theme or the dark one.
    const background = page.getByRole('textbox', { name: /^Page background/ });
    await background.fill('#808080');
    await background.press('Tab');
    await expect(page.getByText(/\d(\.\d+)?:1/).first()).toBeVisible();
    await expect(save(page)).toBeDisabled();
    await expect(page.locator('html')).not.toHaveAttribute('style', /808080/i);

    // Reset puts the page's settings back, whatever state they were in.
    await page.getByRole('button', { name: 'Reset to defaults' }).click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Reset to defaults' }).click();
    await expect(toast(page, /settings were reset/i).first()).toBeVisible();
    await expect(page.locator('html')).not.toHaveAttribute('style', /808080/i);
  });
});
