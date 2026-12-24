import { expect, test, type Locator, type Page } from '@playwright/test';
import { mainMenu, openMenuGroup, signIn } from './support/app';
import { addCompanyWithBranch, choose, confirm, dialog, fill, openList, rowAction, rowWith, save, toast, workInOnlyBranch } from './support/administration';
import { violations } from './support/axe';
import { addComparedRfq } from './support/quotations';
import { USERS } from './support/users';

// From the selected prices to what the customer is asked (docs/adr/0070): charges, profit, approval, and the list of charges the company keeps.

/** The cost sheet's own window. The one of a single item lies over it, and is named after the item. */
const sheet = (page: Page): Locator => page.getByRole('dialog', { name: 'Cost sheet' });
const total = (page: Page): Locator => sheet(page).getByRole('row', { name: /^Total USD/ });
const button = (within: Locator, name: string): Locator => within.getByRole('button', { name, exact: true });

/** Adds a charge in `within` and fills it in; it is the first one there. */
async function addCharge(page: Page, within: Locator, type: string): Promise<Locator> {
  await button(within, 'Add charge').click();
  const charge = within.getByRole('group', { name: 'Charge 1' });
  await charge.getByRole('combobox', { name: /^Type/ }).click();
  await page.getByRole('option', { name: type }).click();
  return charge;
}

test.describe('Cost sheets', () => {
  test.describe.configure({ timeout: 180_000 });

  test('a completed comparison becomes a cost sheet: charges are shared over the items, the profit is added, and whoever approves it sends it back before approving it', async ({ page }) => {
    // The window fades in; axe would measure half-transparent words. Animation is asked to be instant, as some people ask the browser to.
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await signIn(page, USERS.administrator);
    await workInOnlyBranch(page, (await addCompanyWithBranch(page, 'CST')).branch);
    // Ten of each: they cost 130.00, 11,000.00 and 20.00.
    const rfq = await addComparedRfq(page, [[13], [1100], [2]]);

    // Nobody approves cost sheets until the company says who does.
    await page.goto('/operations/rfq-settings');
    await choose(page, 'Role that approves cost sheets', 'System Administrator');
    await expect(toast(page, 'Setting saved.')).toBeVisible();

    await page.goto(`/operations/price-comparisons?view=${rfq.comparison.id}`);
    await button(dialog(page), 'Prepare cost sheet').click();
    await expect(page).toHaveURL(/\/operations\/cost-sheets\?edit=\d+/);
    await expect(sheet(page)).toContainText(rfq.number);

    // Nobody has said what is earned on it, which is not taken for nothing.
    await button(sheet(page), 'Submit for approval').click();
    await expect(sheet(page)).toContainText('Enter the profit percentage, or 0 for none.');

    // One hundredth of what the items cost, so 1.30, 110.00 and 0.20; and 10% on cost and charges.
    const shipping = await addCharge(page, sheet(page), 'Shipping');
    await shipping.getByRole('textbox', { name: 'Amount' }).fill('111.50');
    const profit = sheet(page).getByRole('textbox', { name: 'Profit (%)' });
    await profit.fill('10');
    await expect(sheet(page).getByRole('row', { name: /Example item 1/ })).toContainText('14.44');
    await expect(total(page)).toContainText('12,387.60');

    // The second item has a charge of its own and earns less.
    await button(sheet(page), 'Set the charges and profit of item 2').click();
    const item = page.getByRole('dialog', { name: 'Charges and profit of item 2' });
    const handling = await addCharge(page, item, 'Handling');
    await handling.getByRole('radio', { name: '% of cost' }).click();
    await handling.getByRole('textbox', { name: 'Percentage' }).fill('2');
    await item.getByRole('textbox', { name: 'Profit for this item (%)' }).fill('5');
    expect(await violations(page, { scope: '[role="dialog"]' })).toEqual([]);
    await button(item, 'Put in the table').click();
    await expect(item).toBeHidden();
    await expect(sheet(page).getByRole('row', { name: /Example item 2/ })).toContainText('1,189.65');
    await expect(total(page)).toContainText('12,063.10');

    // Handed in with what is on screen: nothing had to be saved before.
    await button(sheet(page), 'Submit for approval').click();
    await expect(sheet(page)).toContainText('Waiting for approval by System Administrator.');
    await expect(sheet(page).getByRole('textbox', { name: 'Profit (%)' })).toHaveCount(0);
    expect(await violations(page, { scope: '[role="dialog"]' })).toEqual([]);

    // The person is in the role that approves: it goes back with a reason, and can be changed where it stands.
    await button(sheet(page), 'Return').click();
    await page.getByRole('alertdialog').getByRole('textbox', { name: 'Why is it going back?' }).fill('8% is enough here');
    await confirm(page, 'Return');
    await expect(sheet(page)).toContainText('8% is enough here');
    await profit.fill('8');
    await expect(total(page)).toContainText('12,060.10');
    await button(sheet(page), 'Submit for approval').click();
    await button(sheet(page), 'Approve').click();
    await expect(sheet(page)).toContainText(/Approved by .+ on/);

    // The prices it is made from stay as they are now.
    await page.goto(`/operations/price-comparisons?view=${rfq.comparison.id}`);
    await button(dialog(page), 'Change again').click();
    await confirm(page, 'Change again');
    await expect(dialog(page).getByRole('alert')).toContainText(/CS-\d\d-\d+/);

    // The list says what came of it. Changed again, it is a draft that needs approval once more.
    await openList(page, '/operations/cost-sheets', rfq.number);
    const row = rowWith(page, rfq.number);
    await expect(row).toContainText('USD 12,060.10');
    await expect(row).toContainText('Approved');
    await rowAction(page, row, 'View');
    await button(sheet(page), 'Change again').click();
    await confirm(page, 'Change again');
    await expect(profit).toHaveValue('8');
    await expect(button(sheet(page), 'Submit for approval')).toBeVisible();
  });

  test('has an entry in the menu and asks which RFQ it is for, and the company keeps its own list of charges, where one that is used stays', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await workInOnlyBranch(page, (await addCompanyWithBranch(page, 'CSN')).branch);
    const rfq = await addComparedRfq(page, [[5]]);

    await openMenuGroup(page, 'Activity', 'Operations');
    await mainMenu(page).getByRole('link', { name: 'Cost Sheet', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1, name: 'Cost sheets' })).toBeVisible();
    await expect(page.getByText('No cost sheets yet')).toBeVisible();
    await page.getByRole('button', { name: 'Add cost sheet' }).first().click();
    await dialog(page).getByRole('combobox', { name: /^RFQ/ }).fill(rfq.number);
    await page.getByRole('option', { name: new RegExp(rfq.number) }).click();
    await button(dialog(page), 'Prepare cost sheet').click();
    await expect(page).toHaveURL(/\/operations\/cost-sheets\?edit=\d+/);

    const other = await addCharge(page, sheet(page), 'Other');
    await other.getByRole('textbox', { name: 'Description' }).fill('Export licence');
    await other.getByRole('textbox', { name: 'Amount' }).fill('12.50');
    await save(page);

    await openMenuGroup(page, 'Basic', 'Operations');
    await mainMenu(page).getByRole('link', { name: 'Charge Type', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1, name: 'Charge types' })).toBeVisible();
    for (const name of ['Shipping', 'Handling', 'Customs duty', 'Insurance', 'Bank charges', 'Other']) {
      await expect(rowWith(page, name)).toBeVisible();
    }

    await page.getByRole('button', { name: 'Add charge type' }).first().click();
    await fill(page, { Code: 'DEMUR', Name: 'Demurrage' });
    await save(page);
    await expect(rowWith(page, 'Demurrage')).toContainText('Active');

    await rowAction(page, rowWith(page, 'Other'), 'Delete');
    await confirm(page, 'Delete');
    await expect(toast(page, 'Cost sheets use this type. Make it inactive instead of deleting it.')).toBeVisible();
    await expect(rowWith(page, 'Other')).toBeVisible();
  });
});
