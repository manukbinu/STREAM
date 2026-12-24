import { TestBed } from '@angular/core/testing';
import { SUPPLIES, TRADING, bolt, comparisonDetail, comparisonFigures, comparisonItem, comparisonOffer, comparisonRate, gasket, unquoted, valve } from '../../../../testing/comparison';
import { ComparisonDecisions, placeRefusals } from './comparison-decisions';
import type { ComparisonDetail } from './comparison-models';

const NOTHING_DECIDED = { currency: 'USD', rates: [], remarks: null, lines: [] };

describe('ComparisonDecisions', () => {
  function decisions(comparison: Pick<ComparisonDetail, 'figures' | 'remarks'> = comparisonDetail()): ComparisonDecisions {
    const made = TestBed.runInInjectionContext(() => new ComparisonDecisions());
    made.fill(comparison);
    return made;
  }

  /** What is typed in the field of a rate. */
  const type = (made: ComparisonDecisions, currency: string, text: string) => {
    const field = made.form.controls.rates.controls[currency].controls.text;
    field.setValue(text);
    field.markAsDirty();
  };

  describe('what is saved', () => {
    it('is what the form holds, and nothing is decided by it', () => {
      const made = decisions(comparisonDetail({ remarks: 'For the shutdown' }));

      expect(made.form.controls.currency.value).toBe('USD');
      expect(made.form.controls.rates.controls['EUR'].controls.text.value).toBe('1.0859');
      expect(made.form.controls.remarks.value).toBe('For the shutdown');
      expect(made.dirty()).toBe(false);
      expect(made.input()).toEqual({ ...NOTHING_DECIDED, remarks: 'For the shutdown' });
    });

    it('is shown for each item: the lowest price, a supplier that was chosen, or that there is none', () => {
      const items = [
        gasket(),
        valve({ choice: 'supplier', chosenSupplierId: TRADING, selectedSupplierId: TRADING, reason: 'In stock' }),
        unquoted(3),
        unquoted(4, { choice: 'left_out', outcome: 'left_out' }),
        // A price of 0 is never selected by itself: a person chooses.
        comparisonItem(5, [comparisonOffer(TRADING, 0)]),
      ];
      const made = decisions(comparisonDetail({ figures: comparisonFigures({ items }) }));

      expect(items.map((item) => made.answerOf(item))).toEqual([TRADING, TRADING, 'not_quoted', 'left_out', null]);
    });
  });

  describe('choosing for an item', () => {
    it('sends the supplier with the reason, and only the items that were touched', () => {
      const made = decisions();
      made.choose(gasket(), SUPPLIES);
      made.reasonOf(gasket())?.setValue('  In stock  ');

      expect(made.answerOf(gasket())).toBe(SUPPLIES);
      expect(made.dirty()).toBe(true);
      expect(made.input().lines).toEqual([{ key: 'rfq-101', quantity: 10, unitId: 7, choice: 'supplier', supplierId: SUPPLIES, reason: 'In stock' }]);
    });

    it('leaves the item to the lowest price when that is the supplier that is chosen, without a reason', () => {
      const item = gasket({ choice: 'supplier', chosenSupplierId: SUPPLIES, selectedSupplierId: SUPPLIES, reason: 'In stock' });
      const made = decisions(comparisonDetail({ figures: comparisonFigures({ items: [item] }) }));
      expect(made.reasonOf(item)?.value).toBe('In stock');

      made.choose(item, TRADING);

      expect(made.answerOf(item)).toBe(TRADING);
      expect(made.reasonOf(item)).toBeNull();
      expect(made.input().lines).toEqual([{ key: 'rfq-101', quantity: 10, unitId: 7, choice: 'lowest', supplierId: null, reason: null }]);
    });

    it('says that nobody quotes it, or that it is left out, and can say why', () => {
      const made = decisions();
      made.choose(gasket(), 'not_quoted');
      made.choose(valve(), 'left_out');
      made.reasonOf(valve())?.setValue('Bought from stock');

      expect([made.answerOf(gasket()), made.answerOf(valve())]).toEqual(['not_quoted', 'left_out']);
      expect(made.input().lines.map((line) => [line.choice, line.supplierId, line.reason])).toEqual([
        ['not_quoted', null, null],
        ['left_out', null, 'Bought from stock'],
      ]);
    });

    it('is nothing when it is what is on already', () => {
      const made = decisions();
      made.choose(gasket(), TRADING);

      expect(made.dirty()).toBe(false);
    });

    it('goes with another quantity or unit, which stays as it is while nobody changes it', () => {
      const made = decisions();
      made.changeQuantity(gasket(), 10, 7);
      expect(made.dirty()).toBe(false);

      made.changeQuantity(gasket(), 12, 8);

      expect(made.input().lines).toEqual([{ key: 'rfq-101', quantity: 12, unitId: 8, choice: 'lowest', supplierId: null, reason: null }]);
    });
  });

  describe('the exchange rates', () => {
    it('are sent when they are typed, and a field that is emptied takes the rate of the day again', () => {
      const made = decisions();
      type(made, 'EUR', '1.1');
      expect(made.rateSources()).toEqual({ EUR: 'typed' });
      expect(made.input().rates).toEqual([{ currency: 'EUR', rate: 1.1 }]);

      type(made, 'EUR', '');
      expect(made.rateSources()).toEqual({ EUR: 'today' });
      expect(made.input().rates).toEqual([{ currency: 'EUR', rate: null }]);
    });

    it('take the day\'s where the source knows it, whatever was typed', () => {
      const rates = [comparisonRate({ todays: 1.0902 }), comparisonRate({ currency: 'JPY', rate: null, asOf: null, todays: null })];
      const made = decisions(comparisonDetail({ figures: comparisonFigures({ rates }) }));
      type(made, 'EUR', '1.1');

      expect(made.useTodaysRates(rates)).toBe(true);

      expect(made.form.controls.rates.controls['EUR'].controls.text.value).toBe('1.0902');
      expect(made.rateSources()).toEqual({ EUR: 'today', JPY: 'kept' });
      expect(made.input().rates).toEqual([{ currency: 'EUR', rate: null }]);
      expect(made.dirty()).toBe(true);
    });

    it('say that there is none of the day when the source knows none', () => {
      const rates = [comparisonRate({ todays: null })];
      const made = decisions(comparisonDetail({ figures: comparisonFigures({ rates }) }));

      expect(made.useTodaysRates(rates)).toBe(false);
      expect(made.dirty()).toBe(false);
    });

    it('that were typed say nothing about another currency of the comparison', () => {
      const made = decisions();
      type(made, 'EUR', '1.1');
      made.form.controls.currency.setValue('aed');

      expect(made.form.controls.currency.value).toBe('AED');
      expect(made.input()).toMatchObject({ currency: 'AED', rates: [] });
    });

    it('cannot be worked with while one cannot be read, and neither can the currency', () => {
      const made = decisions();
      expect(made.asked()).not.toBeNull();

      type(made, 'EUR', 'about one');
      expect(made.asked()).toBeNull();
      expect(made.form.invalid).toBe(true);

      type(made, 'EUR', '1.1');
      made.form.controls.currency.setValue('US');
      expect(made.asked()).toBeNull();
    });
  });

  describe('in step with what was worked out', () => {
    it('shows the rate that was used where the person typed none, and keeps the one they typed', () => {
      const made = decisions();
      made.follow(comparisonFigures({ rates: [comparisonRate({ rate: 1.09 }), comparisonRate({ currency: 'GBP', rate: 1.27 })] }));
      const shown = () => Object.fromEntries(Object.entries(made.form.controls.rates.controls).map(([currency, group]) => [currency, group.controls.text.value]));
      expect(shown()).toEqual({ EUR: '1.09', GBP: '1.27' });

      type(made, 'EUR', '1.1');
      made.follow(comparisonFigures({ rates: [comparisonRate({ rate: 1.1, byHand: true, asOf: null })] }));

      expect(shown()).toEqual({ EUR: '1.1' });
      expect(made.input().rates).toEqual([{ currency: 'EUR', rate: 1.1 }]);
    });

    it('has an item that a revision asks for, forgets one that is gone, and keeps what was decided about the others', () => {
      const made = decisions();
      made.choose(gasket(), SUPPLIES);
      const added = comparisonItem(4, [comparisonOffer(TRADING, 9, { isLowest: true })], { isAdded: true });

      made.follow(comparisonFigures({ items: [gasket(), added] }));

      expect(Object.keys(made.form.controls.lines.controls)).toEqual(['rfq-101', 'rfq-104']);
      expect(made.answerOf(gasket())).toBe(SUPPLIES);
      expect(made.answerOf(added)).toBe(TRADING);
      expect(made.input().lines.map((line) => line.key)).toEqual(['rfq-101']);
    });
  });

  it('asks for new figures for whatever they depend on, and not for the remarks', () => {
    const made = decisions();
    const before = made.asked();
    made.form.controls.remarks.setValue('For the shutdown');
    expect(made.asked()).toBe(before);

    made.choose(gasket(), 'left_out');
    const first = made.asked();
    expect(first).not.toBe(before);
    // The second item that is touched counts as the first did, and so does another quantity of a third.
    made.choose(valve(), 'left_out');
    const second = made.asked();
    expect(second).not.toBe(first);
    made.changeQuantity(bolt(), 60, 7);
    expect(made.asked()).not.toBe(second);
  });
});

describe('placeRefusals', () => {
  const sent = {
    currency: 'USD',
    rates: [{ currency: 'EUR', rate: 1 }],
    remarks: null,
    lines: [
      { key: 'rfq-101', quantity: 1, unitId: 7, choice: 'supplier' as const, supplierId: SUPPLIES, reason: null },
      { key: 'rfq-102', quantity: 0, unitId: 7, choice: 'lowest' as const, supplierId: null, reason: null },
    ],
  };
  const items = [gasket(), valve()];

  it('puts what is wrong beside the field of what was sent', () => {
    expect(placeRefusals({ 'rates[0].rate': ['Too large.'], 'lines[0].reason': ['Too long.'], remarks: ['Too long.'], currency: ['Unknown.'] }, sent, items)).toEqual({
      'rates.EUR.text': ['Too large.'],
      'lines.rfq-101.reason': ['Too long.'],
      remarks: ['Too long.'],
      currency: ['Unknown.'],
    });
  });

  it('tells what has no field of its own by its item, and what is about all of them as it is', () => {
    expect(placeRefusals({ 'lines[1].quantity': ['Enter more than 0.'], 'lines[1].unitId': ['Not a unit.'], lines: ['The items have changed.'], rates: ['Too many rates.'] }, sent, items)).toEqual({
      'Item 2': ['Item 2: Enter more than 0.', 'Item 2: Not a unit.'],
      'The items': ['The items have changed.'],
      'The exchange rates': ['Too many rates.'],
    });
  });

  it('names an item that is not on screen any more by what it was sent as', () => {
    expect(placeRefusals({ 'lines[0].supplierId': ['Not a supplier.'] }, sent, [])).toEqual({ 'Item rfq-101': ['Item rfq-101: Not a supplier.'] });
  });
});
