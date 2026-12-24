import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { HANDELS, SUPPLIES, TRADING, comparisonNote, comparisonOffer, comparisonSupplier, gasket, valve } from '../../../../testing/comparison';
import { wordsOf } from '../../../../testing/dom';
import type { ComparisonItem, ComparisonOffer } from './comparison-models';
import { ComparisonOfferCell } from './comparison-offer';

describe('ComparisonOfferCell', () => {
  interface Shown {
    readonly item?: ComparisonItem;
    readonly supplierId?: number;
    readonly selected?: boolean;
    readonly editable?: boolean;
    readonly currency?: string | null;
  }

  function create({ item = gasket(), supplierId = TRADING, selected = false, editable = true, currency = 'USD' }: Shown = {}) {
    const fixture = TestBed.createComponent(ComparisonOfferCell);
    const chosen = vi.fn();
    fixture.componentInstance.chosen.subscribe(chosen);
    fixture.componentRef.setInput('item', item);
    fixture.componentRef.setInput('supplier', comparisonSupplier(supplierId));
    fixture.componentRef.setInput('figures', { currency, decimals: 2 });
    fixture.componentRef.setInput('selected', selected);
    fixture.componentRef.setInput('editable', editable);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, chosen, element, radio: element.querySelector<HTMLInputElement>('input[type="radio"]'), words: wordsOf(element) };
  }

  /** The gasket with only this offer for it. */
  const offering = (offer: ComparisonOffer): ComparisonItem => gasket({ offers: [offer] });

  it('is a radio button with the price, which says whose it is and for what, with the word at the lowest one', async () => {
    const { element, radio, words } = create({ selected: true });

    expect(words).toContain('13.00');
    expect(words).toContain('Lowest');
    expect(words).toContain('14 days');
    expect(radio?.checked).toBe(true);
    expect(radio?.name).toBe('comparison-rfq-101');
    expect(wordsOf(radio?.closest('label') as HTMLElement)).toBe('13.00 from SED-S003 · Sample Trading FZE for item 1, Spiral gasket');
    await expectNoAxeViolations(element);
  });

  it('selects the supplier', () => {
    const { chosen, radio } = create({ supplierId: SUPPLIES });
    expect(radio?.checked).toBe(false);

    radio?.click();

    expect(chosen).toHaveBeenCalledOnce();
  });

  it('says under a converted price what the supplier wrote', () => {
    const { words } = create({ supplierId: HANDELS });

    expect(words).toContain('13.90');
    expect(words).toContain('EUR 12.80 · 14 days');
    expect(words).not.toContain('Lowest');
  });

  it('says what is offered and where it is from', () => {
    const { words } = create({ item: offering(comparisonOffer(TRADING, 13, { offeredManufacturer: 'Kestrel Flow', offeredPartNumber: 'KF-2300', countryOfOrigin: 'DE', deliveryDays: 0 })) });

    expect(words).toContain('From stock · Kestrel Flow KF-2300 · DE');
  });

  it('has no button for a price that cannot be compared, and says why', () => {
    const { radio, words } = create({
      item: offering(comparisonOffer(TRADING, 13, { price: null, amount: null, canBeSelected: false, notes: [comparisonNote('other_unit', 'Priced for 1 M, not EA.', true)] })),
    });

    expect(radio).toBeNull();
    expect(words).toContain('USD 13.00 Not compared');
    expect(words).toContain('Priced for 1 M, not EA.');
    // What the supplier wrote is said once: it is the price above.
    expect(words.match(/USD 13\.00/g)).toHaveLength(1);
  });

  it('does not say at every price that the currency is still to be chosen: that is said once, above the table', () => {
    const { words } = create({
      item: offering(comparisonOffer(TRADING, 13, { price: null, canBeSelected: false, notes: [comparisonNote('currency_to_choose', 'Choose the currency of the comparison.', true)] })),
      currency: null,
    });

    expect(words).toContain('USD 13.00 Not compared');
    expect(words).not.toContain('Choose the currency');
  });

  it('points out what is unusual about a price that can be selected', () => {
    const { radio, words } = create({ item: offering(comparisonOffer(TRADING, 0, { notes: [comparisonNote('zero_price', 'The price is 0.')] })) });

    expect(radio).not.toBeNull();
    expect(words).toContain('0.00');
    expect(words).toContain('The price is 0.');
  });

  it('says when a supplier gave no price, and when it was not asked', () => {
    expect(create({ item: valve(), supplierId: HANDELS }).words).toBe('Not quoted');
    expect(create({ item: gasket({ offers: [] }) }).words).toBe('Not asked');
  });

  it('opens long remarks, and shows short ones', () => {
    const short = create({ item: offering(comparisonOffer(TRADING, 13, { remarks: 'Ex works.' })) });
    expect(short.words).toContain('Ex works.');
    expect(short.element.querySelector('details')).toBeNull();

    const long = create({ item: offering(comparisonOffer(TRADING, 13, { remarks: 'Subject to the availability of the material at the mill. '.repeat(3) })) });
    expect(long.element.querySelector('details')?.open).toBe(false);
    expect(wordsOf(long.element.querySelector('summary') as HTMLElement)).toBe('Remarks');
  });

  it('is only read when nothing can be changed: the selected one says so, not only by its weight', async () => {
    const { element, radio, words } = create({ selected: true, editable: false });

    expect(radio).toBeNull();
    expect(words).toContain('13.00');
    expect(element.querySelector('[role="img"][aria-label="Selected"]')).not.toBeNull();
    await expectNoAxeViolations(element);

    expect(create({ supplierId: SUPPLIES, editable: false }).element.querySelector('[aria-label="Selected"]')).toBeNull();
  });
});
