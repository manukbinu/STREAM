import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { HANDELS, TRADING, comparisonNote, comparisonSupplier } from '../../../../testing/comparison';
import { wordsOf } from '../../../../testing/dom';
import { ComparisonSuppliers } from './comparison-suppliers';

describe('ComparisonSuppliers', () => {
  const figures = {
    suppliers: [
      comparisonSupplier(TRADING, { validUntil: '2027-01-31', deliveryTerms: 'DDP Abu Dhabi', remarks: 'Prices are EXW Dubai, packing extra' }),
      comparisonSupplier(HANDELS, { version: 2, validUntil: '2026-12-01', notes: [comparisonNote('not_checked', 'Not checked yet.'), comparisonNote('expired', 'Valid until 1 Dec 2026, which has passed.')] }),
    ],
    withoutPrices: [
      { supplierId: 21, code: 'SED-S021', name: 'Quiet Traders WLL', quotationId: 121, quotationNumber: 'SQ-26-00021' },
      { supplierId: 22, code: 'SED-S022', name: 'Silent Supplies', quotationId: null, quotationNumber: null },
    ],
  };

  function create(linked: boolean) {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(ComparisonSuppliers);
    fixture.componentRef.setInput('figures', figures);
    fixture.componentRef.setInput('linked', linked);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const rows = () => [...element.querySelectorAll('tbody tr')].map((row) => [...row.querySelectorAll('th, td')].map((cell) => wordsOf(cell)));
    return { element, rows };
  }

  it('says which quotation the prices of each supplier are from, and which version of it, with what the supplier was asked for, what it says itself, and what is pointed out', async () => {
    const { element, rows } = create(true);

    expect([...element.querySelectorAll('thead th')].map((cell) => wordsOf(cell))).toEqual(['Supplier', 'Quotation', 'Valid until', 'Delivery terms asked for', "Supplier's remarks", 'Pointed out']);

    expect(rows().slice(0, 2)).toEqual([
      ['SED-S003 · Sample Trading FZE', 'SQ-26-00003 Original', '31 Jan 2027', 'DDP Abu Dhabi', 'Prices are EXW Dubai, packing extra', ''],
      ['SED-S014 · Muster Handels GmbH', 'SQ-26-00014 Revision 2', '1 Dec 2026', '', '', 'Not checked yet. Valid until 1 Dec 2026, which has passed.'],
    ]);
    expect([...element.querySelectorAll('a')].map((link) => link.getAttribute('href'))).toEqual([
      '/operations/supplier-quotations?view=103',
      '/operations/supplier-quotations?view=114',
      '/operations/supplier-quotations?view=121',
    ]);
    await expectNoAxeViolations(element);
  });

  it('names those that were asked and have given no price yet, after the others', () => {
    const { rows } = create(true);

    expect(rows().slice(2)).toEqual([
      ['SED-S021 · Quiet Traders WLL', 'SQ-26-00021 No price yet', '', '', '', ''],
      ['SED-S022 · Silent Supplies', 'No price yet', '', '', '', ''],
    ]);
  });

  it('is only read when the person may not see quotations, or would lose something by going there', () => {
    const { element, rows } = create(false);

    expect(element.querySelector('a')).toBeNull();
    expect(rows()[0][1]).toBe('SQ-26-00003 Original');
  });
});
