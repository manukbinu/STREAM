import { expect, test } from '@playwright/test';
import { expireTokenOnNextCall, mainMenu, signIn, signOut, submitSignIn } from './support/app';
import { USERS } from './support/users';

// Two tabs of one browser share the refresh cookie and talk to each other: what one does to the session, the other must see.
test.describe('two tabs', () => {
  test('a second tab is signed in without asking, from the session the first one opened', async ({ context, page }) => {
    await signIn(page, USERS.member);

    const second = await context.newPage();
    await second.goto('/');

    await expect(second).toHaveURL(/\/$/);
    await expect(mainMenu(second)).toBeVisible();
  });

  test('signing out in one tab signs the other out too, and says why', async ({ context, page }) => {
    await signIn(page, USERS.member);
    const second = await context.newPage();
    await second.goto('/');
    await expect(mainMenu(second)).toBeVisible();

    await signOut(page);

    await expect(second).toHaveURL(/\/login/);
    await expect(second.getByText('You were signed out in another tab.')).toBeVisible();
  });

  test('signing in in one tab takes the other, which was showing the sign-in page, into the application', async ({ context, page }) => {
    const second = await context.newPage();
    await second.goto('/login');

    await page.goto('/login');
    await submitSignIn(page, USERS.member);
    await expect(page).toHaveURL(/\/$/);

    await expect(second).toHaveURL(/\/$/);
    await expect(mainMenu(second)).toBeVisible();
  });

  test('two tabs renewing the session at once never look like theft: both carry on', async ({ context, page }) => {
    await signIn(page, USERS.member);
    const second = await context.newPage();
    await second.goto('/');
    await expect(mainMenu(second)).toBeVisible();

    // Both tabs find their access token refused at the same moment, so both ask for a new one with the same cookie.
    await expireTokenOnNextCall(page, '/api/v1/me/permissions');
    await expireTokenOnNextCall(second, '/api/v1/me/permissions');
    await Promise.all([page.reload(), second.reload()]);

    await expect(mainMenu(page)).toBeVisible();
    await expect(mainMenu(second)).toBeVisible();
    await expect(page).toHaveURL(/\/$/);
    await expect(second).toHaveURL(/\/$/);
  });

  test("somebody else signing in in another tab ends this tab's session instead of showing the wrong person's data", async ({ page }) => {
    await signIn(page, USERS.member);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Dashboard');

    // What another tab says when a different person has signed in on the shared cookie (a second sign-in cannot be opened from the
    // sign-in page of a browser that is already signed in, so the message itself is sent).
    await page.evaluate(() => new BroadcastChannel('erp.auth').postMessage({ type: 'signed-in', userId: 987654321 }));

    await expect(page).toHaveURL(/\/login/);
    await expect(page.getByText('Someone signed in as a different user in another tab.')).toBeVisible();
  });

  test('a session that ended while the tab was away sends the person to sign in, and signing in starts at the dashboard', async ({ page }) => {
    await signIn(page, USERS.member);
    await page.goto('/settings/typography');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Typography');

    // The cookie is gone (as when the server ended the session, or the browser was closed and the session cookie lapsed).
    await page.context().clearCookies();
    await page.reload();

    await expect(page).toHaveURL(/\/login$/);
    await submitSignIn(page, USERS.member);
    await expect(page).toHaveURL(/^https?:\/\/localhost:\d+\/$/);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Dashboard');
  });
});
