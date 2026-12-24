import { expect, test, type Locator, type Page } from '@playwright/test';
import { mainMenu, openMenuGroup, signIn } from './support/app';
import { addCompanyWithBranch, confirm, dialog, openList, rowAction, rowWith, workInOnlyBranch } from './support/administration';
import { violations } from './support/axe';
import { addQuotedRfq } from './support/quotations';
import { USERS } from './support/users';

// What the suppliers of an RFQ ask, side by side (docs/adr/0069): from the RFQ to the comparison, selecting, completing, and changing it again.

/** The price of a supplier for an item: a radio button, which says whose it is and for what. */
const price = (page: Page, amount: string, supplier: string, item: number): Locator => dialog(page).getByRole('radio', { name: `${amount} from ${supplier} for item ${item},` });
const total = (page: Page): Locator => dialog(page).getByRole('row', { name: /^Total USD/ });

test.describe('Price comparisons', () => {
  test.describe.configure({ timeout: 180_000 });

  test('the lowest price of each item is selected, another supplier needs a reason, and a completed one stays as it is until it is changed again', async ({ page }) => {
    // The window fades in; axe would measure half-transparent words. Animation is asked to be instant, as some people ask the browser to.
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await signIn(page, USERS.administrator);
    await workInOnlyBranch(page, (await addCompanyWithBranch(page, 'PRC')).branch);
    // The first supplier is the lowest for the first item, the second for the second; the third item has a price of the first supplier only.
    const rfq = await addQuotedRfq(page, [
      [13, 14.2],
      [1180, 1100],
      [2.1, null],
    ]);
    const [first, second] = rfq.suppliers;

    // From the RFQ: the way there is beside its suppliers.
    await page.goto(`/operations/rfqs?view=${rfq.id}`);
    await dialog(page).getByRole('tab', { name: /^Suppliers/ }).click();
    await dialog(page).getByRole('button', { name: 'Compare prices' }).click();
    await expect(page).toHaveURL(/\/operations\/price-comparisons\?edit=\d+/);
    await expect(dialog(page)).toContainText(rfq.number);

    await expect(price(page, '13.00', first, 1)).toBeChecked();
    await expect(price(page, '1,100.00', second, 2)).toBeChecked();
    await expect(price(page, '2.10', first, 3)).toBeChecked();
    // 130.00 and 11,000.00 and 21.00.
    await expect(total(page)).toContainText('11,151.00');
    expect(await violations(page, { scope: '[role="dialog"]' })).toEqual([]);

    // With the keyboard: the arrow goes to the next supplier of the item and selects it. That one is dearer, so it needs a reason.
    await price(page, '13.00', first, 1).focus();
    await page.keyboard.press('ArrowRight');
    await expect(price(page, '14.20', second, 1)).toBeChecked();
    await expect(total(page)).toContainText('11,163.00');

    await dialog(page).getByRole('button', { name: 'Complete' }).click();
    const reason = dialog(page).getByRole('textbox', { name: 'Reason for item 1' });
    await expect(reason).toBeFocused();
    await reason.fill('In stock');

    // The quotations were typed in and nobody has checked them, which is pointed out and takes a yes.
    await dialog(page).getByRole('button', { name: 'Complete' }).click();
    await expect(page.getByRole('alertdialog')).toContainText('Not checked yet.');
    await confirm(page, 'Complete');
    // Said by the toast, which a screen reader hears while the window is still open.
    await expect(page.getByRole('status').getByText(/is completed\.$/)).toBeAttached();
    await expect(dialog(page)).toContainText('This price comparison is completed, so it stays as it is.');
    await expect(dialog(page).getByRole('radio')).toHaveCount(0);
    await expect(dialog(page).getByRole('button', { name: 'Close', exact: true }).last()).toBeFocused();
    await page.keyboard.press('Enter');
    // Closing it leads back to where the person came from: the RFQ.
    await expect(page).toHaveURL(new RegExp(`/operations/rfqs\\?view=${rfq.id}$`));
    await expect(page.getByRole('dialog', { name: 'RFQ' })).toContainText(rfq.number);

    // The list says what came of it.
    await openList(page, '/operations/price-comparisons', rfq.number);
    const row = rowWith(page, rfq.number);
    await expect(row).toContainText('3 of 3');
    await expect(row).toContainText('USD 11,163.00');
    await expect(row).toContainText('Completed');

    // Changed again: it is a draft, with what was decided still in it.
    await rowAction(page, row, 'View');
    await dialog(page).getByRole('button', { name: 'Change again' }).click();
    await confirm(page, 'Change again');
    await expect(price(page, '14.20', second, 1)).toBeChecked();
    await expect(dialog(page).getByRole('textbox', { name: 'Reason for item 1' })).toHaveValue('In stock');
  });

  test('has an entry in the menu, asks which RFQ to compare, and says when an RFQ has no prices yet', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await workInOnlyBranch(page, (await addCompanyWithBranch(page, 'PRN')).branch);
    const rfq = await addQuotedRfq(page, [[null]]);

    await openMenuGroup(page, 'Activity', 'Operations');
    await mainMenu(page).getByRole('link', { name: 'Price Comparison', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1, name: 'Price comparisons' })).toBeVisible();
    await expect(page.getByText('No price comparisons yet')).toBeVisible();

    // Nobody has given a price for this RFQ, so it is not offered here, and the RFQ says why there is nothing to compare.
    await page.getByRole('button', { name: 'Add price comparison' }).first().click();
    await dialog(page).getByRole('combobox', { name: /^RFQ/ }).fill(rfq.number);
    await expect(page.getByRole('option')).toHaveCount(0);
    await page.keyboard.press('Escape');

    await page.goto(`/operations/rfqs?view=${rfq.id}`);
    await dialog(page).getByRole('tab', { name: /^Suppliers/ }).click();
    await dialog(page).getByRole('button', { name: 'Compare prices' }).click();
    await expect(dialog(page)).toContainText(`No supplier has given a price for ${rfq.number} yet.`);
  });
});
