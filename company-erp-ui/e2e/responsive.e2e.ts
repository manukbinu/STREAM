import { expect, test, type Page } from '@playwright/test';
import { mainMenu, signIn } from './support/app';
import { USERS } from './support/users';

const SIZES = {
  desktop: { width: 1280, height: 800 },
  tablet: { width: 768, height: 1024 },
  phone: { width: 390, height: 844 },
} as const;

/** The page never scrolls sideways: whatever is too wide for the window is a bug. */
async function expectNoSidewaysScroll(page: Page) {
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  expect(overflow).toBeLessThanOrEqual(0);
}

/**
 * What the Typography setting does when a person chooses "Larger": the engine writes this one custom property on the page. Written here
 * directly, so the choice is not kept on the account the other tests share; one frame later the layout has settled and can be measured.
 */
async function atLargestText(page: Page) {
  await page.evaluate(() => document.documentElement.style.setProperty('--erp-text-scale', '1.25'));
  await page.evaluate(() => new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(resolve))));
}

test.describe('from desktop to phone', () => {
  test('the sign-in page fits every size', async ({ page }) => {
    for (const [name, size] of Object.entries(SIZES)) {
      await page.setViewportSize(size);
      await page.goto('/login');

      await expect(page.getByRole('button', { name: 'Sign in' }), name).toBeVisible();
      await expectNoSidewaysScroll(page);
    }
  });

  test('on a desktop the menu is always there; on a tablet and a phone it is a drawer that opens over the page', async ({ page }) => {
    await signIn(page, USERS.administrator);

    await expect(mainMenu(page)).toBeVisible();
    await expect(page.getByRole('button', { name: 'Open menu' })).toBeHidden();
    await expectNoSidewaysScroll(page);

    for (const size of [SIZES.tablet, SIZES.phone]) {
      await page.setViewportSize(size);
      await expect(mainMenu(page)).toBeHidden();
      await expectNoSidewaysScroll(page);

      await page.getByRole('button', { name: 'Open menu' }).click();
      await expect(mainMenu(page)).toBeVisible();
      await expect(mainMenu(page).getByRole('button', { name: 'Logout' })).toBeVisible();
      // The keyboard starts in the drawer, and the page behind it cannot be reached.
      await expect(page.getByRole('complementary', { name: 'Application' }).locator(':focus')).toHaveCount(1);
      // (`inert` is what takes the page out of reach of the keyboard and of assistive technology; the unit tests check where it is set.)
      expect(await page.evaluate(() => document.querySelector('header')?.closest('[inert]') !== null)).toBe(true);

      await page.keyboard.press('Escape');
      await expect(mainMenu(page)).toBeHidden();
      await expect(page.getByRole('button', { name: 'Open menu' })).toBeFocused();
    }
  });

  test('the Administration lists fit a tablet and a phone, and the record modal fits the screen', async ({ page }) => {
    await signIn(page, USERS.administrator);

    for (const size of [SIZES.tablet, SIZES.phone]) {
      await page.setViewportSize(size);
      for (const path of ['/administration/companies', '/administration/branches', '/administration/users', '/administration/roles', '/administration/financial-years', '/administration/financial-periods', '/administration/activity-log']) {
        await page.goto(path);
        await expect(page.getByRole('main')).toBeVisible();
        await expectNoSidewaysScroll(page);
      }

      await page.goto('/administration/companies');
      await page.getByRole('button', { name: 'Add company' }).first().click();
      const modal = page.getByRole('dialog');
      await expect(modal).toBeVisible();
      const box = await modal.boundingBox();
      expect(box).not.toBeNull();
      expect(box!.x).toBeGreaterThanOrEqual(0);
      expect(box!.x + box!.width).toBeLessThanOrEqual(size.width);
      expect(box!.y + box!.height).toBeLessThanOrEqual(size.height);
      await page.keyboard.press('Escape');
    }
  });

  test('choosing something from the drawer goes there and closes it', async ({ page }) => {
    await signIn(page, USERS.member);
    await page.setViewportSize(SIZES.phone);

    await page.getByRole('button', { name: 'Open menu' }).click();
    await mainMenu(page).getByRole('link', { name: 'Typography' }).click();

    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Typography');
    await expect(mainMenu(page)).toBeHidden();
    await expectNoSidewaysScroll(page);
  });

  test('widening the window while the drawer is open puts the menu back beside the page', async ({ page }) => {
    await signIn(page, USERS.member);
    await page.setViewportSize(SIZES.tablet);
    await page.getByRole('button', { name: 'Open menu' }).click();

    await page.setViewportSize(SIZES.desktop);

    await expect(mainMenu(page)).toBeVisible();
    expect(await page.evaluate(() => document.querySelector('main')?.closest('[inert]') === null)).toBe(true);
    await page.getByRole('main').click();
  });

  test('every page of the application fits the phone', async ({ page }) => {
    await page.setViewportSize(SIZES.phone);
    await signIn(page, USERS.member);

    for (const path of ['/', '/settings/theme', '/settings/typography', '/settings/navbar', '/settings/sidebar', '/settings/layout', '/administration/companies', '/nowhere']) {
      await page.goto(path);
      await expect(page.getByRole('main')).toBeVisible();
      await expectNoSidewaysScroll(page);
    }
  });

  test('on a small phone with the largest text every page still fits: a long working context is cut short, not spilled over the edge', async ({ page }) => {
    await page.setViewportSize({ width: 375, height: 800 });
    await signIn(page, USERS.administrator);

    for (const path of ['/', '/settings/typography', '/administration/companies', '/administration/financial-periods']) {
      await page.goto(path);
      await expect(page.getByRole('main')).toBeVisible();
      await atLargestText(page);
      await expectNoSidewaysScroll(page);
    }
  });
});
