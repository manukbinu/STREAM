import { expect, test } from '@playwright/test';
import { field, mainMenu, menuEntries, openMenuGroup, signIn, signOut, submitSignIn } from './support/app';
import { createUser } from './support/create-users';
import { USERS, testPassword } from './support/users';

test.describe('signing in and out', () => {
  test('an administrator signs in, sees the whole menu with Logout last, and signs out', async ({ page }) => {
    await signIn(page, USERS.administrator);

    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Dashboard');
    await openMenuGroup(page, 'Basic'); // the menu is fetched after the page appears; its sections are closed until they are opened
    await expect(mainMenu(page).getByRole('link', { name: 'Company' })).toBeVisible();
    const entries = await menuEntries(page);
    expect(entries).toEqual(expect.arrayContaining(['Basic', 'Activity', 'Report', 'Settings', 'Company', 'Branch', 'User', 'Role', 'Activity Log', 'Typography', 'Theme']));
    expect(entries.at(-1)).toBe('Logout');

    await signOut(page);
    await expect(page.getByText('You have been signed out.')).toBeVisible();
  });

  test('someone with no roles sees only their own settings, and lands on the dashboard', async ({ page }) => {
    await signIn(page, USERS.member);

    await expect(mainMenu(page).getByRole('link', { name: 'Theme' })).toBeVisible();
    const entries = await menuEntries(page);
    expect(entries).toEqual(expect.arrayContaining(['Typography', 'Theme']));
    expect(entries).not.toContain('Company');
    expect(entries.at(-1)).toBe('Logout');
    await expect(page.getByText('Nothing to show yet')).toBeVisible();
  });

  test('a wrong password says so without saying which part was wrong, and keeps the person on the page', async ({ page }) => {
    await page.goto('/login');

    // An account that does not exist: the answer is the same, and nobody real is locked out by the test.
    await submitSignIn(page, { username: 'nobody-by-this-name' }, { password: 'not the password' });

    await expect(page.getByRole('main').getByRole('alert')).toContainText('The username or password is incorrect.');
    await expect(page).toHaveURL(/\/login$/);
    await expect(field(page, 'Password')).toHaveValue('');
    await expect(field(page, 'Password')).toBeFocused();
  });

  test('empty fields are explained before anything is sent', async ({ page }) => {
    await page.goto('/login');
    let sent = false;
    await page.route('**/api/v1/auth/login', (route) => {
      sent = true;
      return route.continue();
    });

    await page.getByRole('button', { name: 'Sign in' }).click();

    await expect(page.getByText('Username or email is required')).toBeVisible();
    await expect(page.getByText('Password is required')).toBeVisible();
    expect(sent).toBe(false);
  });

  test('the password can be shown, and hidden again', async ({ page }) => {
    await page.goto('/login');
    const password = field(page, 'Password');
    await password.fill('a secret');

    await page.getByRole('button', { name: 'Show password' }).click();
    await expect(password).toHaveAttribute('type', 'text');
    await page.getByRole('button', { name: 'Hide password' }).click();
    await expect(password).toHaveAttribute('type', 'password');
  });

  test('a page that needs a sign-in sends the person to sign in, and signing in starts at the dashboard, whatever page was asked for', async ({ page }) => {
    await page.goto('/administration/companies');
    await expect(page).toHaveURL(/\/login$/);

    await submitSignIn(page, USERS.administrator);

    await expect(page).toHaveURL(/^https?:\/\/localhost:\d+\/$/);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Dashboard');

    // The page that was asked for is one press away, and opens as it always did.
    await page.goto('/administration/companies');
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Companies');
    await expect(page.getByRole('button', { name: 'Add company' })).toBeVisible();
  });

  test('an address that names a page, or leaves the site, is never followed after signing in', async ({ page }) => {
    await page.goto('/login?returnUrl=%2F%2Fexample.org');

    await submitSignIn(page, USERS.member);

    // Home, on this site: not example.org, whatever port this site is served on.
    await expect(page).toHaveURL(/^https?:\/\/localhost:\d+\/$/);
  });

  test('a person who is already signed in is sent away from the sign-in page', async ({ page }) => {
    await signIn(page, USERS.member);

    await page.goto('/login');

    await expect(page).toHaveURL(/\/$/);
  });

  test('a reload keeps the person signed in; signing out ends it for good', async ({ page }) => {
    await signIn(page, USERS.member);

    await page.reload();
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Dashboard');

    await signOut(page);
    await page.goto('/');
    await expect(page).toHaveURL(/\/login$/);
    await page.reload();
    await expect(page).toHaveURL(/\/login$/);
  });

  test('"remember me" is offered, and the session survives a reload', async ({ page }) => {
    await page.goto('/login');
    await submitSignIn(page, USERS.member, { remember: true });
    await expect(page).toHaveURL(/\/$/);

    await page.reload();

    await expect(page).toHaveURL(/\/$/);
    await expect(mainMenu(page)).toBeVisible();
  });
});

test.describe('a required password change', () => {
  // One person has to change their password in each of these, and changing it is not undone by itself: start each from the beginning.
  test.beforeEach(async () => {
    await createUser(USERS.forced, testPassword());
  });

  test('blocks everything until it is done, then lets the person in and keeps the new password', async ({ page }) => {
    const newPassword = `${testPassword()}-changed`;
    await page.goto('/login');
    await submitSignIn(page, USERS.forced);
    await expect(page).toHaveURL(/\/change-password/);
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Choose a new password');

    // The rest of the application is out of reach.
    await page.goto('/settings/theme');
    await expect(page).toHaveURL(/\/change-password/);

    // The server's own reasons are shown beside the field they are about.
    await field(page, 'Current password').fill(testPassword());
    await field(page, 'New password').fill('short');
    await field(page, 'Confirm new password').fill('short');
    await page.getByRole('button', { name: 'Change password' }).click();
    await expect(page.getByText('Use at least 10 characters.')).toBeVisible();

    await field(page, 'New password').fill(newPassword);
    await field(page, 'Confirm new password').fill(newPassword);
    await page.getByRole('button', { name: 'Change password' }).click();

    // They tried to open the Theme page while it was required, so that is where they are taken once it is done.
    await expect(page).toHaveURL(/\/settings\/theme$/);
    await expect(page.getByRole('region', { name: 'Notifications' }).getByText('Your password was changed.')).toBeVisible();

    await signOut(page);
    await submitSignIn(page, USERS.forced, { password: newPassword });
    await expect(page).toHaveURL(/\/$/);
  });

  test('says when the current password is wrong', async ({ page }) => {
    await page.goto('/login');
    await submitSignIn(page, USERS.forced);
    await expect(page).toHaveURL(/\/change-password/);

    await field(page, 'Current password').fill('not my password');
    await field(page, 'New password').fill('a perfectly good new password');
    await field(page, 'Confirm new password').fill('a perfectly good new password');
    await page.getByRole('button', { name: 'Change password' }).click();

    await expect(page.getByText('The current password is incorrect.')).toBeVisible();
    await expect(field(page, 'Current password')).toBeFocused();
  });

  test('can be left by signing out instead', async ({ page }) => {
    await page.goto('/login');
    await submitSignIn(page, USERS.forced);
    await expect(page).toHaveURL(/\/change-password/);

    await page.getByRole('button', { name: 'Sign out instead' }).click();

    await expect(page).toHaveURL(/\/login/);
  });
});
