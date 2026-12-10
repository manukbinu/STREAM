import { expect, test, type ConsoleMessage } from '@playwright/test';
import { signIn } from './support/app';
import { USERS } from './support/users';

// What the gateway sends with the application is a content security policy: scripts only from the application itself. This is the test that has it
// enforced in a real browser (the other tests run with it bypassed so that the accessibility checks can put their script in the page), and it only
// has something to look at when the application is served by the gateway: run the suite with E2E_PRODUCTION=1 and E2E_BASE_URL=https://localhost:7100
// against a production build (docs/runbook-local.md).

test.use({ bypassCSP: false });
test.skip(process.env['E2E_PRODUCTION'] !== '1', 'Only the gateway sends the policy: run against the production build served by it.');

test.describe('The content security policy', () => {
  test.describe.configure({ timeout: 120_000 });

  test('is sent with the page, and nothing the application does is blocked by it', async ({ page }) => {
    const refused: string[] = [];
    const record = (message: ConsoleMessage) => {
      if (/content security policy|refused to (apply|load|execute|connect)/i.test(message.text())) {
        refused.push(message.text());
      }
    };
    page.on('console', record);
    page.on('pageerror', (error) => refused.push(error.message));
    await page.addInitScript(() => {
      (window as unknown as { __violations: string[] }).__violations = [];
      document.addEventListener('securitypolicyviolation', (event) => (window as unknown as { __violations: string[] }).__violations.push(`${event.violatedDirective} ${event.blockedURI}`));
    });

    // The sign-in page, with the policy it was sent with.
    const response = await page.goto('/login');
    const policy = response?.headers()['content-security-policy'] ?? '';
    expect(policy).toContain("script-src 'self'");
    expect(policy).not.toContain("'unsafe-eval'");
    await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible();

    // Signed in, on the screens that draw the most: the theme engine writes styles as the person changes them, the matrix and the tables are large.
    await signIn(page, USERS.administrator);
    for (const path of ['/', '/settings/theme', '/administration/companies', '/administration/roles', '/administration/financial-years', '/administration/activity-log']) {
      await page.goto(path);
      await expect(page.getByRole('main')).toBeVisible();
    }

    // A record opens in the modal, and the theme is changed (the engine applies it at once).
    await page.goto('/administration/companies');
    await page.getByRole('button', { name: 'Add company' }).first().click();
    await expect(page.getByRole('dialog')).toBeVisible();
    await page.keyboard.press('Escape');
    await page.goto('/settings/theme');
    await page.getByRole('radio', { name: 'Dark' }).first().click();
    await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');

    const events = await page.evaluate(() => (window as unknown as { __violations: string[] }).__violations);
    expect(events, 'nothing the page needs was blocked').toEqual([]);
    expect(refused, 'the browser said nothing about a policy').toEqual([]);
  });

  test('stops an inline script, which is what the policy is for', async ({ page }) => {
    await page.goto('/login');

    const ran = await page.evaluate(() => {
      const script = document.createElement('script');
      script.textContent = 'window.__injected = true';
      document.head.appendChild(script);
      return (window as unknown as { __injected?: boolean }).__injected === true;
    });

    expect(ran).toBe(false);
  });
});
