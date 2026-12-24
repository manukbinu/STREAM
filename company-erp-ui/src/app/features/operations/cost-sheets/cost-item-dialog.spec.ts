import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ModalService } from '@erp/ui';
import { afterEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { HANDLING, INSURANCE, SHIPPING, costNotQuoted, crating, gasketCost, valveCost, valveWithItsOwn } from '../../../../testing/cost-sheet';
import { buttonByName, fieldByLabel, textOf, typeInto, wordsOf } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { wordsUnder } from '../../../../testing/item-lines';
import type { OfferedChargeTypes } from './charge-type-choices';
import type { ItemTerms } from './cost-decisions';
import { CostItemDialog, type CostItemData } from './cost-item-dialog';

const NOTHING: ItemTerms = { profitPercent: null, charges: [] };
const CRATE = { chargeTypeId: HANDLING.id, description: 'Crating for sea freight', basis: 'amount', value: 50, currency: 'EUR' } as const;

describe('CostItemDialog', () => {
  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string, root: ParentNode = dialog()) => fieldByLabel(root, label) as HTMLInputElement;
  const charge = (number: number) => dialog().querySelector(`[role="group"][aria-label="Charge ${number}"]`) as HTMLElement;
  const put = () => buttonByName(dialog(), 'Put in the table').click();

  async function open(data: Partial<CostItemData> = {}, mode: 'edit' | 'view' = 'edit') {
    const chargeTypes = signal<OfferedChargeTypes | undefined>({ types: [SHIPPING, HANDLING, INSURANCE], failed: false });
    const ref = TestBed.inject(ModalService).open<CostItemDialog, ItemTerms, CostItemData>(CostItemDialog, {
      title: 'Charges and profit of item 2',
      mode,
      size: 'xl',
      data: { item: valveCost(), terms: NOTHING, sheet: { currency: 'USD', decimals: 2, profitPercent: 10 }, chargeTypes, ...data },
    });
    const closed = vi.fn();
    ref.closed.subscribe(closed);
    await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeInstanceOf(HTMLFormElement));
    return closed;
  }

  it('says which item it is, whose price it has and what it is charged already, and takes a charge and a profit of its own', async () => {
    const closed = await open();
    const words = wordsOf(dialog());
    for (const said of ['Item 2 Ball valve 2"', 'Quantity 2 EA', 'Supplier SED-S008 · Example Supplies LLC', 'Cost USD 2,200.00', 'Share of the charges for the whole RFQ USD 220.00', 'No charges for this item alone.']) {
      expect(words).toContain(said);
    }
    expect(field('Profit for this item (%)').value).toBe('');
    expect(field('Profit for this item (%)').placeholder).toBe('10');
    expect(wordsUnder(field('Profit for this item (%)'))).toBe('Left empty, it takes the 10% of the cost sheet.');
    await expectNoAxeViolations(dialog());

    buttonByName(dialog(), 'Add charge').click();
    await vi.waitFor(() => expect(charge(1)).toBeInstanceOf(HTMLElement));
    await chooseOption(charge(1), 'Type', 'Handling');
    typeInto(field('Description', charge(1)), 'Crating for sea freight');
    typeInto(field('Amount', charge(1)), '50');
    typeInto(field('Currency', charge(1)), 'eur');
    typeInto(field('Profit for this item (%)'), '12.5');
    put();

    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith({ profitPercent: 12.5, charges: [CRATE] }));
  });

  it('starts from what is set for it, and takes that away again', async () => {
    const closed = await open({ item: valveWithItsOwn(), terms: { profitPercent: 12.5, charges: [CRATE] } });
    expect(field('Amount', charge(1)).value).toBe('50');
    expect(field('Profit for this item (%)').value).toBe('12.5');

    buttonByName(dialog(), 'Remove charge 1').click();
    typeInto(field('Profit for this item (%)'), '');
    put();

    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith(NOTHING));
  });

  it('does not close with a charge that is not filled in, or a profit that cannot be read', async () => {
    const closed = await open({ terms: { profitPercent: null, charges: [CRATE] } });

    typeInto(field('Amount', charge(1)), '');
    put();
    await vi.waitFor(() => expect(wordsUnder(field('Amount', charge(1)))).toBe('Enter the amount.'));
    expect(document.activeElement).toBe(field('Amount', charge(1)));

    typeInto(field('Amount', charge(1)), '50');
    typeInto(field('Profit for this item (%)'), '12,5');
    put();
    await vi.waitFor(() => expect(wordsUnder(field('Profit for this item (%)'))).toBe('Enter a percentage from 0 to 1000, such as 7.5.'));
    expect(closed).not.toHaveBeenCalled();
  });

  it('leaves out a line that nothing was put into', async () => {
    const closed = await open();
    buttonByName(dialog(), 'Add charge').click();
    await vi.waitFor(() => expect(charge(1)).toBeInstanceOf(HTMLElement));

    put();

    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith(NOTHING));
  });

  it('can set something for an item that has no supplier, about which it says nothing', async () => {
    await open({ item: costNotQuoted(4), sheet: { currency: 'USD', decimals: 2, profitPercent: null } });

    expect(wordsOf(dialog())).not.toContain('Supplier');
    expect(wordsOf(dialog())).not.toContain('Share of the charges');
    expect(wordsUnder(field('Profit for this item (%)'))).toBe('Left empty, it takes the profit of the cost sheet.');
  });

  it('is only read in a cost sheet that is only looked at', async () => {
    await open({ item: valveWithItsOwn(), terms: { profitPercent: 12.5, charges: [CRATE] } }, 'view');

    expect(wordsOf(dialog())).toContain('Profit 12.5%, set for this item');
    expect([...dialog().querySelectorAll('tbody tr')].map((row) => wordsOf(row))).toEqual(['Handling Crating for sea freight EUR 50.00 53.51']);
    expect(dialog().querySelector('input')).toBeNull();
    expect([...dialog().querySelectorAll('button')].map((button) => textOf(button))).not.toContain('Put in the table');
    await expectNoAxeViolations(dialog());
  });

  it('says of one with only a profit, or only a charge, of its own what it takes from the sheet', async () => {
    await open({ item: gasketCost({ ownProfitPercent: 20, profitPercent: 20 }) }, 'view');
    expect(wordsOf(dialog())).toContain('Profit 20%, set for this item');
    expect(wordsOf(dialog())).toContain('No charges for this item alone.');
    TestBed.inject(ModalService).closeAll();
    await vi.waitFor(() => expect(dialog()).toBeNull());

    await open({ item: gasketCost({ ownCharges: [crating()] }) }, 'view');
    expect(wordsOf(dialog())).toContain('Profit 10%, as in the cost sheet');
  });
});
