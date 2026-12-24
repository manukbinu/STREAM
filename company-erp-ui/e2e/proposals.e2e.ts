import { expect, test, type Locator, type Page } from '@playwright/test';
import { mainMenu, openMenuGroup, signIn } from './support/app';
import { addCompanyWithBranch, confirm, dialog, openList, rowAction, rowWith, save, toast, workInOnlyBranch } from './support/administration';
import { violations } from './support/axe';
import { addCostedRfq } from './support/quotations';
import { USERS } from './support/users';

// What the customer is offered (docs/adr/0071): from the approved prices, through a revision, to the end. No mail goes out here: the proposals are marked as sent another way.

/** The proposal's own window. The ones it opens lie over it, and have names of their own. */
const proposal = (page: Page): Locator => page.getByRole('dialog', { name: 'Proposal', exact: false }).first();
const button = (within: Locator, name: string): Locator => within.getByRole('button', { name, exact: true });
const tab = (page: Page, name: string): Promise<void> => proposal(page).getByRole('tab', { name: new RegExp(`^${name}`) }).click();
const row = (page: Page, name: RegExp): Locator => proposal(page).getByRole('row', { name });

/** Says that a person sends it through the customer's portal. */
async function markSent(page: Page, name: RegExp): Promise<void> {
  await button(proposal(page), 'Mark as sent another way').click();
  const how = page.getByRole('dialog', { name });
  await how.getByRole('textbox', { name: 'How is it sent?' }).fill('SAP Ariba');
  await how.getByRole('button', { name: /^Mark as sent/ }).click();
  await expect(how).toBeHidden();
}

test.describe('Proposals', () => {
  test.describe.configure({ timeout: 180_000 });

  test('an approved cost sheet becomes a proposal, which the customer has changed once and then accepts: all three records are locked until somebody reopens them', async ({ page }) => {
    // The window fades in; axe would measure half-transparent words. Animation is asked to be instant, as some people ask the browser to.
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await signIn(page, USERS.administrator);
    await workInOnlyBranch(page, (await addCompanyWithBranch(page, 'PRP')).branch);
    // Ten of each, with 10% of profit: 14.30 and 1,210.00 a piece.
    const rfq = await addCostedRfq(page, [[13], [1100]]);

    await page.goto(`/operations/cost-sheets?view=${rfq.costSheet.id}`);
    await button(dialog(page), 'Prepare proposal').click();
    await expect(page).toHaveURL(/\/operations\/proposals\?edit=\d+/);
    await expect(row(page, /Example item 1/)).toContainText('14.30');
    await expect(row(page, /^Total without VAT USD/)).toContainText('12,243.00');
    await expect(row(page, /^VAT 5%/)).toContainText('612.15');
    await expect(row(page, /^Total USD/)).toContainText('12,855.15');

    // An item in other words, and terms of its own.
    await button(proposal(page), 'Change how item 1 reads').click();
    const item = page.getByRole('dialog', { name: 'How item 1 reads' });
    await item.getByRole('textbox', { name: 'Make' }).fill('');
    expect(await violations(page, { scope: '[role="dialog"]' })).toEqual([]);
    await button(item, 'Put in the table').click();
    await expect(row(page, /Example item 1/)).toContainText('Changed for this proposal');
    await tab(page, 'Terms');
    await proposal(page).getByRole('textbox', { name: 'Valid for (days)' }).fill('30');
    await button(proposal(page), 'Write new terms').click();
    const terms = page.getByRole('dialog', { name: /terms/i }).last();
    await terms.getByRole('textbox', { name: 'Title' }).fill('Warranty');
    await terms.getByRole('textbox', { name: 'Wording' }).fill('Twelve months from delivery.');
    await button(terms, 'Put in the proposal').click();
    await expect(proposal(page)).toContainText('1. Warranty');

    // A mail needs an address, and nothing goes without one.
    await button(proposal(page), 'Send').click();
    await expect(proposal(page)).toContainText('Enter the address the proposal goes to.');

    await markSent(page, /as sent another way/);
    await expect(proposal(page)).toContainText('Sent through SAP Ariba');
    await tab(page, 'Files');
    await expect(row(page, /\.pdf/)).toContainText('Sent to the customer');
    await expect(row(page, /\.xlsx/)).toContainText('Sent to the customer');
    expect(await violations(page, { scope: '[role="dialog"]' })).toEqual([]);

    // Once the customer has the prices the cost sheet stays as it is.
    const address = page.url().replace('edit=', 'view=');
    await page.goto(`/operations/cost-sheets?edit=${rfq.costSheet.id}`);
    await expect(dialog(page)).toContainText('Start a new revision of the proposal to change it.');
    await expect(button(dialog(page), 'Change again')).toHaveCount(0);

    // The customer wants it cheaper: a new version of all three, which has no price until its cost sheet is approved.
    await page.goto(address);
    await button(proposal(page), 'New revision').click();
    await page.getByRole('alertdialog').getByRole('textbox', { name: 'What did the customer ask for?' }).fill('A lower price');
    await page.getByRole('alertdialog').getByRole('button', { name: /revision/i }).click();
    await expect(proposal(page)).toContainText('The customer asked for: A lower price');
    await expect(proposal(page)).toContainText('The cost sheet is not approved.');
    await page.goto(`/operations/cost-sheets?edit=${rfq.costSheet.id}`);
    await dialog(page).getByRole('textbox', { name: 'Profit (%)' }).fill('5');
    await expect(dialog(page).getByRole('row', { name: /Example item 1/ })).toContainText('14.30');
    await expect(dialog(page).getByRole('row', { name: /Example item 1/ })).toContainText('13.65');
    await button(dialog(page), 'Submit for approval').click();
    await button(dialog(page), 'Approve').click();
    await expect(dialog(page)).toContainText(/Approved by .+ on/);

    await page.goto(address.replace('view=', 'edit='));
    await expect(row(page, /^Total without VAT USD/)).toContainText('11,686.50');
    await expect(row(page, /Example item 1/)).toContainText('Changed for this proposal');
    await markSent(page, /as sent another way/);

    // The one before is as the customer got it.
    await proposal(page).getByRole('combobox', { name: 'Version' }).click();
    await page.getByRole('option', { name: /Original/ }).click();
    await expect(row(page, /^Total without VAT USD/)).toContainText('12,243.00');
    await proposal(page).getByRole('combobox', { name: 'Version' }).click();
    await page.getByRole('option', { name: /Revision 1/ }).click();

    await button(proposal(page), 'Finalise').click();
    const order = page.getByRole('dialog', { name: /^Finalise/ });
    await order.getByRole('textbox', { name: "Customer's order number" }).fill('4500099123');
    await button(order, 'Finalise').click();
    await expect(proposal(page)).toContainText("The customer's order: 4500099123.");
    await page.goto(`/operations/price-comparisons?edit=${rfq.comparison.id}`);
    await expect(dialog(page)).toContainText('The proposal is finalised, so this price comparison is locked.');

    await openList(page, '/operations/proposals', rfq.number);
    const listed = rowWith(page, rfq.number);
    await expect(listed).toContainText('Revision 1');
    await expect(listed).toContainText('USD 11,686.50');
    await expect(listed).toContainText('Finalised');
    await rowAction(page, listed, 'View');
    await button(proposal(page), 'Reopen').click();
    await page.getByRole('alertdialog').getByRole('textbox').fill('The order was withdrawn');
    await page.getByRole('alertdialog').getByRole('button', { name: 'Reopen' }).click();
    await expect(proposal(page)).toContainText(/Reopened on .+: The order was withdrawn\./);
    await expect(button(proposal(page), 'New revision')).toBeVisible();
  });

  test('has an entry in the menu and asks which RFQ it is for, and one that has gone nowhere can be deleted', async ({ page }) => {
    await signIn(page, USERS.administrator);
    await workInOnlyBranch(page, (await addCompanyWithBranch(page, 'PRN')).branch);
    const rfq = await addCostedRfq(page, [[5]]);

    // What the company starts every proposal with.
    await page.goto('/operations/rfq-settings');
    await page.getByRole('textbox', { name: 'VAT (%)' }).fill('');
    await page.getByRole('button', { name: 'Save proposal settings' }).click();
    await expect(page.getByRole('button', { name: 'Save proposal settings' })).toBeDisabled();

    await openMenuGroup(page, 'Activity', 'Operations');
    await mainMenu(page).getByRole('link', { name: 'Proposal', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1, name: 'Proposals' })).toBeVisible();
    await expect(page.getByText('No proposals yet')).toBeVisible();
    await page.getByRole('button', { name: 'Add proposal' }).first().click();
    await dialog(page).getByRole('combobox', { name: /^RFQ/ }).fill(rfq.number);
    await page.getByRole('option', { name: new RegExp(rfq.number) }).click();
    await button(dialog(page), 'Prepare proposal').click();
    await expect(page).toHaveURL(/\/operations\/proposals\?edit=\d+/);
    await expect(row(page, /^Total USD/)).toContainText('55.00');
    await expect(row(page, /^VAT/)).toHaveCount(0);
    await tab(page, 'Terms');
    await proposal(page).getByRole('textbox', { name: 'Payment terms' }).fill('Net 60');
    await save(page);

    await rowAction(page, rowWith(page, rfq.number), 'Delete');
    await confirm(page, 'Delete');
    await expect(toast(page, /deleted/)).toBeVisible();
    await expect(page.getByText('No proposals yet')).toBeVisible();
  });
});
