import { expect, test, type Page } from '@playwright/test';
import { mainMenu, signIn, signOut } from './support/app';
import { USERS } from './support/users';

const html = (page: Page) => page.locator('html');
const inPage = (page: Page) => page.getByRole('main');
/** The toasts as a person sees them; the live regions beside them say the same words to a screen reader, and are not what is meant. */
const toasts = (page: Page) => page.getByRole('region', { name: 'Notifications' });

async function openSettings(page: Page, name: 'Theme' | 'Typography' | 'Navbar' | 'Sidebar' | 'Layout') {
  await mainMenu(page).getByRole('link', { name }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText(name);
}

/** Saves, and waits until it has been saved: the footer says so. (A toast from an earlier save may still be on screen, so a toast proves nothing.) */
async function save(page: Page) {
  await expect(page.getByText('You have changes that are not saved yet.')).toBeVisible();
  await page.getByRole('button', { name: 'Save', exact: true }).click();
  await expect(page.getByText('Everything you see here is saved to your account.')).toBeVisible();
}

/**
 * Puts the person's saved appearance back to the defaults, whatever a test left. A screen forgets only its own settings, so the ones these tests
 * change (the text size, on Typography, and the colour theme, on Theme) are each reset on their own screen; the test ends on Theme.
 */
async function resetAppearance(page: Page) {
  await openSettings(page, 'Typography');
  await page.getByRole('button', { name: 'Reset to defaults' }).click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Reset to defaults' }).click();
  await expect(toasts(page).getByText('Your typography settings were reset.')).toBeVisible();

  await openSettings(page, 'Theme');
  await page.getByRole('button', { name: 'Reset to defaults' }).click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Reset to defaults' }).click();
  await expect(toasts(page).getByText('Your appearance settings were reset.')).toBeVisible();
}

test.describe('appearance follows the person', () => {
  test('a theme and a text size are saved to the account, kept on reload, and found again in another browser', async ({ page, browser }) => {
    await signIn(page, USERS.member);
    await resetAppearance(page);

    await inPage(page).getByRole('radio', { name: 'Dark' }).click();
    await expect(html(page)).toHaveAttribute('data-theme', 'dark');
    await save(page);

    await openSettings(page, 'Typography');
    await inPage(page).getByRole('radio', { name: 'Larger' }).click();
    await expect.poll(() => html(page).evaluate((element) => getComputedStyle(element).fontSize)).toBe('20px');
    await save(page);

    await page.reload();
    await expect(html(page)).toHaveAttribute('data-theme', 'dark');
    await expect.poll(() => html(page).evaluate((element) => getComputedStyle(element).fontSize)).toBe('20px');

    // Another browser has none of this one's storage: what it shows comes from the account.
    const elsewhere = await browser.newContext();
    const other = await elsewhere.newPage();
    await signIn(other, USERS.member);
    await expect(html(other)).toHaveAttribute('data-theme', 'dark');
    await expect.poll(() => html(other).evaluate((element) => getComputedStyle(element).fontSize)).toBe('20px');
    await elsewhere.close();

    await resetAppearance(page);
    await expect(html(page)).not.toHaveAttribute('data-theme', 'dark');
  });

  test('the next person at the same computer starts with the defaults', async ({ page }) => {
    await signIn(page, USERS.member);
    await resetAppearance(page);
    await inPage(page).getByRole('radio', { name: 'Dark' }).click();
    await save(page);

    await signOut(page);

    const stored = await page.evaluate(() => window.localStorage.getItem('erp.appearance'));
    expect(stored).toBeNull();
    await expect(html(page)).toHaveAttribute('data-theme', /light|dark/); // whatever the computer itself prefers

    await signIn(page, USERS.other);
    await expect(html(page)).not.toHaveAttribute('data-theme', 'dark');

    // Put the first person's account back as it was.
    await signOut(page);
    await signIn(page, USERS.member);
    await resetAppearance(page);
  });

  test('changes that are not saved are a preview: leaving asks first, and discarding puts everything back', async ({ page }) => {
    await signIn(page, USERS.member);
    await resetAppearance(page);
    await inPage(page).getByRole('radio', { name: 'Dark' }).click();
    await expect(html(page)).toHaveAttribute('data-theme', 'dark');
    await expect(page.getByText('You have changes that are not saved yet.')).toBeVisible();

    await mainMenu(page).getByRole('link', { name: 'Typography' }).click();
    const question = page.getByRole('alertdialog');
    await expect(question).toContainText('Discard changes?');

    await question.getByRole('button', { name: 'Keep editing' }).click();
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Theme');
    await expect(html(page)).toHaveAttribute('data-theme', 'dark');

    await mainMenu(page).getByRole('link', { name: 'Typography' }).click();
    await page.getByRole('alertdialog').getByRole('button', { name: 'Discard' }).click();
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Typography');
    await expect(html(page)).not.toHaveAttribute('data-theme', 'dark');
  });

  test('the quick switch in the top bar changes the theme and keeps it', async ({ page }) => {
    await signIn(page, USERS.member);
    await resetAppearance(page);

    await page.getByRole('banner').getByRole('radio', { name: 'Dark' }).click();
    await expect(html(page)).toHaveAttribute('data-theme', 'dark');

    await page.reload();
    await expect(html(page)).toHaveAttribute('data-theme', 'dark');
    await resetAppearance(page);
  });
});
