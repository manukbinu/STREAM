import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { boltCost, costFigures, costNotQuoted, figuresWithItsOwn, gasketCost, newFigures, valveCost, valveWithItsOwn } from '../../../../testing/cost-sheet';
import { buttonByName, wordsOf } from '../../../../testing/dom';
import type { CostFigures } from './cost-sheet-models';
import { CostTable } from './cost-table';

describe('CostTable', () => {
  function create(figures: CostFigures = costFigures(), editable = true) {
    const fixture = TestBed.createComponent(CostTable);
    fixture.componentRef.setInput('figures', figures);
    fixture.componentRef.setInput('editable', editable);
    const opened = vi.fn();
    fixture.componentInstance.itemOpened.subscribe(opened);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const cells = (row: Element) => [...row.querySelectorAll('th, td')].map((cell) => wordsOf(cell));
    const row = (number: number) => cells(element.querySelectorAll('tbody tr')[number - 1]);
    const sums = () => cells(element.querySelector('tfoot tr') as Element);
    const buttons = () => [...element.querySelectorAll('button')].map((button) => button.getAttribute('aria-label'));
    return { element, row, sums, buttons, opened };
  }

  it('says of every item whose price it is, what it costs, what comes on top and what the customer is asked, and sums it up', async () => {
    const { element, row, sums } = create();

    expect([...element.querySelectorAll('thead th')].map((heading) => wordsOf(heading))).toEqual(['Item', 'Supplier', 'Quantity', 'Unit cost', 'Cost', 'Charges', 'Profit', 'Unit price', 'Amount']);
    expect(row(1)[0]).toContain('1. Spiral gasket SED-I001 · Customer line 10 · Flexa FG-4 Specification DN100 PN16');
    expect(row(1).slice(1)).toEqual(['SED-S003 · Sample Trading FZE 14 days', '10 EA', '13.00', '130.00', '13.00', '14.30 10%', '15.73', '157.30']);
    expect(row(2).slice(1)).toEqual(['SED-S008 · Example Supplies LLC From stock', '2 EA', '1,100.00', '2,200.00', '220.00', '242.00 10%', '1,331.00', '2,662.00']);
    expect(row(3).slice(1)).toEqual(['SED-S014 · Muster Handels GmbH 28 days', '50 EA', '2.00', '100.00', '10.00', '11.00 10%', '2.42', '121.00']);
    expect(sums()).toEqual(['Total USD', '', '', '', '2,430.00', '243.00', '267.30', '', '2,940.30']);
    await expectNoAxeViolations(element);
  });

  it('has the unit price of the version before beside the new one', () => {
    const { element, row } = create(costFigures({ items: [gasketCost({ previousUnitPrice: 14.5 }), valveCost({ previousUnitPrice: null })] }));

    expect(wordsOf(element.querySelector('thead') as HTMLElement)).toContain('Profit Previous Unit price');
    expect(row(1)).toContain('14.50');
  });

  it('says which charges and which profit are an item\'s own', () => {
    const { row, sums } = create(figuresWithItsOwn());

    expect(row(2).slice(5)).toEqual(['273.51 53.51 its own', '309.19 12.5%, its own', '1,391.35', '2,782.70']);
    expect(row(1)[5]).toBe('13.00');
    expect(sums().slice(4)).toEqual(['2,430.00', '296.51', '334.49', '', '3,061.00']);
  });

  it('says why a price is not the lowest, for whoever approves it', () => {
    const { row } = create(costFigures({ items: [gasketCost({ notLowest: true, reason: 'In stock, and the others need six weeks.' })] }));

    expect(row(1)[1]).toBe('SED-S003 · Sample Trading FZE 14 days Not the lowest price In stock, and the others need six weeks.');
  });

  it('has no figures for an item that nobody quotes, and says so of one that is still to be decided', () => {
    const { element, row } = create(costFigures({ items: [costNotQuoted(1, { reason: 'Nobody makes it any more.' }), costNotQuoted(2, { outcome: null })] }));

    expect(row(1).slice(1)).toEqual(['Not quoted', '10 EA', '', '', '', '', '', '']);
    expect(element.querySelector('tbody tr')?.getAttribute('data-tone')).toBe('muted');
    expect(row(2)[1]).toBe('To be decided');
  });

  it('has the costs and nothing that depends on the profit while nobody has entered it', () => {
    const { row, sums } = create(newFigures());

    expect(row(1).slice(3)).toEqual(['13.00', '130.00', '0.00', '', '', '']);
    expect(sums()).toEqual(['Total USD', '', '', '', '2,430.00', '0.00', '', '', '']);
  });

  it('opens the charges and the profit of an item: of every one while they can be set', () => {
    const { element, buttons, opened } = create();
    expect(buttons()).toEqual([1, 2, 3].map((number) => `Set the charges and profit of item ${number}`));

    buttonByName(element, 'Set the charges and profit of item 2').click();

    expect(opened).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ key: 'rfq-102' }));
  });

  it('opens them only where there is something to see when it is only looked at', async () => {
    const { element, buttons, opened } = create(costFigures({ items: [gasketCost({ ownProfitPercent: 20 }), valveWithItsOwn(), boltCost()] }), false);
    expect(buttons()).toEqual(['See the charges and profit of item 1', 'See the charges and profit of item 2']);

    buttonByName(element, 'See the charges and profit of item 2').click();

    expect(opened).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ key: 'rfq-102' }));
    await expectNoAxeViolations(element);
  });

  it('says that there are none when the comparison leaves every one out', () => {
    const { element } = create(costFigures({ items: [], cost: 0, chargesTotal: 0, profit: 0, total: 0 }));

    expect(wordsOf(element)).toContain('No items The price comparison leaves out every item.');
  });

  it('writes amounts with the decimals of the currency, and a very small unit price with four', () => {
    const { row, sums } = create(
      costFigures({ currency: 'JPY', decimals: 0, items: [valveCost({ unitCost: 0.0135, cost: 1, unitPrice: 0.0149, amount: 1 })], cost: 1, chargesTotal: 0, profit: 0, total: 1 }),
    );

    expect([row(1)[3], row(1)[7], row(1)[8]]).toEqual(['0.0135', '0.0149', '1']);
    expect(sums()[0]).toBe('Total JPY');
  });
});
