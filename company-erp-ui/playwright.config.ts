import { defineConfig } from '@playwright/test';

/**
 * End-to-end tests: a real browser, the real application and the real platform (gateway, services, PostgreSQL). Nothing is mocked except
 * where a test has to make something happen that waiting would not (an access token expiring).
 *
 *   scripts/dev/run-all.sh                 the platform (and the Angular dev server) must be running
 *   npm run e2e                            runs everything
 *
 * The browser is the Google Chrome installed on the machine (`channel: 'chrome'`), so nothing is downloaded. The test users are created
 * by `e2e/global-setup.ts` with the migrator's `create-user` command (development only); the real administrator is never touched.
 */
export default defineConfig({
  testDir: 'e2e',
  // Not `*.spec.ts`: those are the unit tests, which Vitest runs.
  testMatch: /.*\.e2e\.ts$/,
  globalSetup: './e2e/global-setup.ts',
  // The tests share a database and sign the same users in and out: they run one after another.
  workers: 1,
  fullyParallel: false,
  retries: 0,
  timeout: 45_000,
  expect: { timeout: 8_000 },
  reporter: [['list']],
  use: {
    baseURL: process.env['E2E_BASE_URL'] ?? 'http://localhost:4200',
    channel: 'chrome',
    viewport: { width: 1280, height: 800 },
    ignoreHTTPSErrors: true,
    // Against the production build served by the gateway (E2E_PRODUCTION=1) the page is sent with a content security policy, which would also stop the
    // accessibility checks from putting their script in the page: they run without it, and e2e/csp.e2e.ts is the test that has it enforced.
    bypassCSP: process.env['E2E_PRODUCTION'] === '1',
    // Something that is not going to appear should fail the test in seconds, not after the whole test's allowance.
    actionTimeout: 10_000,
    navigationTimeout: 20_000,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    // The tests read the page the way a person does; the app is in English and its text is part of what is being tested.
    locale: 'en-GB',
    timezoneId: 'UTC',
  },
});
