import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { costCharge, crating } from '../../../../testing/cost-sheet';
import { textOf, wordsOf } from '../../../../testing/dom';
import { ChargeList } from './charge-list';
import type { CostCharge } from './cost-sheet-models';

describe('ChargeList', () => {
  function create(charges: readonly CostCharge[], currency: string | null = 'USD') {
    const fixture = TestBed.createComponent(ChargeList);
    fixture.componentRef.setInput('label', 'Charges for the whole RFQ');
    fixture.componentRef.setInput('charges', charges);
    fixture.componentRef.setInput('currency', currency);
    fixture.componentRef.setInput('decimals', 2);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { element, rows: () => [...element.querySelectorAll('tbody tr')].map((row) => [...row.querySelectorAll('th, td')].map((cell) => wordsOf(cell))) };
  }

  it('says of each what it is for, what was entered and what it comes to', async () => {
    const { element, rows } = create([costCharge(), crating(), costCharge({ basis: 'percentage', value: 5, currency: null, amount: 121.5 })]);

    expect([...element.querySelectorAll('thead th')].map((heading) => textOf(heading))).toEqual(['Type', 'Description', 'Charge', 'In USD']);
    expect(rows()).toEqual([
      ['Shipping', '', 'USD 243.00', '243.00'],
      ['Handling', 'Crating for sea freight', 'EUR 50.00', '53.51'],
      ['Shipping', '', '5% of the cost', '121.50'],
    ]);
    await expectNoAxeViolations(element);
  });

  it('has two that are the same in every word, and one that nobody knows the rate of', () => {
    const { element, rows } = create([costCharge(), costCharge(), crating({ amount: null })], null);

    expect(rows()).toHaveLength(3);
    expect(rows()[2]).toEqual(['Handling', 'Crating for sea freight', 'EUR 50.00', '']);
    expect(textOf(element.querySelectorAll('thead th')[3])).toBe('Comes to');
  });

  it('says that there are none', () => {
    const { element } = create([]);

    expect(textOf(element)).toBe('No charges.');
    expect(element.querySelector('table')).toBeNull();
  });
});
