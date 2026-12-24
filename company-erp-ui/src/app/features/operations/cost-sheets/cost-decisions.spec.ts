import { TestBed } from '@angular/core/testing';
import { comparisonRate } from '../../../../testing/comparison';
import { HANDLING, INSURANCE, SHIPPING, boltCost, costCharge, costFigures, costSheetDetail, crating, figuresWithItsOwn, gasketCost, newFigures, valveCost, valveWithItsOwn } from '../../../../testing/cost-sheet';
import { chargeLine } from './charge-lines';
import { CostDecisions } from './cost-decisions';
import type { CostSheetDetail } from './cost-sheet-models';

const SHIPPING_243 = { chargeTypeId: SHIPPING.id, description: null, basis: 'amount', value: 243, currency: 'USD' };
const CRATING = { chargeTypeId: HANDLING.id, description: 'Crating for sea freight', basis: 'amount', value: 50, currency: 'EUR' } as const;

describe('CostDecisions', () => {
  function decisions(sheet: Pick<CostSheetDetail, 'figures' | 'remarks'> = costSheetDetail()): CostDecisions {
    const made = TestBed.runInInjectionContext(() => new CostDecisions());
    made.fill(sheet);
    return made;
  }

  const typeProfit = (made: CostDecisions, text: string) => {
    made.form.controls.profitPercent.setValue(text);
    made.form.controls.profitPercent.markAsDirty();
  };

  describe('what is saved', () => {
    it('is what the form holds, and nothing is decided by it', () => {
      const made = decisions(costSheetDetail({ remarks: 'For the shutdown', figures: figuresWithItsOwn() }));

      expect(made.form.controls.charges.getRawValue()).toEqual([{ chargeTypeId: SHIPPING.id, description: '', basis: 'amount', value: '243', currency: 'USD' }]);
      expect(made.form.controls.profitPercent.value).toBe('10');
      expect(made.form.controls.rates.controls['EUR'].controls.text.value).toBe('1.0702');
      expect(made.form.controls.remarks.value).toBe('For the shutdown');
      expect(made.dirty()).toBe(false);
      expect(made.input()).toEqual({ profitPercent: 10, charges: [SHIPPING_243], items: [], rates: [], remarks: 'For the shutdown' });
    });

    it('is nothing yet for a sheet that has just been made: no profit is not a wrong one', () => {
      const made = decisions(costSheetDetail({ figures: newFigures() }));

      expect(made.form.valid).toBe(true);
      expect(made.input()).toEqual({ profitPercent: null, charges: [], items: [], rates: [], remarks: null });
    });

    it('takes the place of what was there when the record is read again', () => {
      const made = decisions(costSheetDetail({ figures: figuresWithItsOwn() }));
      typeProfit(made, '15');
      made.form.controls.charges.push(chargeLine({ chargeTypeId: INSURANCE.id, value: '5', currency: 'USD' }));

      made.fill(costSheetDetail());

      expect(made.input()).toEqual({ profitPercent: 10, charges: [SHIPPING_243], items: [], rates: [], remarks: null });
      expect(made.form.controls.rates.controls['EUR']).toBeUndefined();
      expect(made.dirty()).toBe(false);
    });
  });

  describe('the charges for the whole RFQ', () => {
    it('are sent all together, without the lines that do not count yet', () => {
      const made = decisions();
      made.form.controls.charges.push(chargeLine({ currency: 'USD' }));
      made.form.controls.charges.push(chargeLine({ chargeTypeId: INSURANCE.id, basis: 'percentage', value: '1.5', currency: 'USD' }));

      expect(made.input().charges).toEqual([SHIPPING_243, { chargeTypeId: INSURANCE.id, description: null, basis: 'percentage', value: 1.5, currency: null }]);
    });

    it('have what each comes to, by its line: one that does not count has none', () => {
      const made = decisions();
      const { charges } = made.form.controls;
      charges.insert(0, chargeLine({ currency: 'USD' }));
      charges.push(chargeLine({ chargeTypeId: INSURANCE.id, basis: 'percentage', value: '1.5', currency: 'USD' }));

      made.follow(costFigures({ charges: [costCharge(), costCharge({ chargeTypeId: INSURANCE.id, basis: 'percentage', value: 1.5, currency: null, amount: 36.45 })] }));

      expect(charges.controls.map((line) => made.amounts().get(line))).toEqual([undefined, 243, 36.45]);
    });
  });

  describe('what is set for one item', () => {
    it('is what is saved for it until somebody sets something else, and only then it is sent', () => {
      const made = decisions(costSheetDetail({ figures: figuresWithItsOwn() }));
      expect(made.termsOf(valveWithItsOwn())).toEqual({ profitPercent: 12.5, charges: [CRATING] });

      made.setTerms(valveWithItsOwn(), { profitPercent: 12.5, charges: [CRATING] });
      expect(made.dirty()).toBe(false);

      made.setTerms(gasketCost(), { profitPercent: 20, charges: [] });
      expect(made.dirty()).toBe(true);
      expect(made.input().items).toEqual([{ key: 'rfq-101', profitPercent: 20, charges: [] }]);
      expect(made.termsOf(gasketCost())).toEqual({ profitPercent: 20, charges: [] });
    });

    it('stays when the figures come back, and an item the comparison offers since then has nothing set', () => {
      const made = decisions(costSheetDetail({ figures: costFigures({ items: [gasketCost()] }) }));
      made.setTerms(gasketCost(), { profitPercent: 20, charges: [] });

      made.follow(costFigures({ items: [gasketCost({ ownProfitPercent: 20, profitPercent: 20 }), valveCost()] }));

      expect(made.input().items).toEqual([{ key: 'rfq-101', profitPercent: 20, charges: [] }]);
      made.setTerms(valveCost(), { profitPercent: null, charges: [CRATING] });
      expect(made.input().items).toHaveLength(2);
    });

    it('is nothing for an item that has gone', () => {
      const made = decisions(costSheetDetail({ figures: costFigures({ items: [gasketCost()] }) }));
      made.setTerms(boltCost(), { profitPercent: 5, charges: [] });

      expect(made.input().items).toEqual([]);
      expect(made.dirty()).toBe(false);
    });
  });

  describe('the question that stands', () => {
    it('is another one as soon as anything is decided that the figures depend on, and the same for a remark', () => {
      const made = decisions();
      const first = made.asked();

      made.form.controls.remarks.setValue('For the shutdown');
      expect(made.asked()).toBe(first);
      expect(made.question().remarks).toBeNull();

      typeProfit(made, '12.5%');
      expect(made.asked()).not.toBe(first);
      expect(made.question().profitPercent).toBe(12.5);
    });

    it('cannot be asked while the profit or a rate cannot be read, and can while a charge is still being filled in', () => {
      const made = decisions(costSheetDetail({ figures: figuresWithItsOwn() }));

      typeProfit(made, '12,5');
      expect(made.asked()).toBeNull();
      typeProfit(made, '12.5');
      made.form.controls.rates.controls['EUR'].controls.text.setValue('about one');
      expect(made.asked()).toBeNull();
      made.form.controls.rates.controls['EUR'].controls.text.setValue('1.1');
      expect(made.asked()).not.toBeNull();
      expect(made.rateSources()).toEqual({ EUR: 'typed' });
      expect(made.input().rates).toEqual([{ currency: 'EUR', rate: 1.1 }]);

      const before = made.asked();
      made.form.controls.charges.push(chargeLine({ chargeTypeId: INSURANCE.id, currency: 'USD' }));
      expect(made.asked()).toBe(before);
      expect(made.form.invalid).toBe(true);
    });

    it('has the rate of the day taken wherever the source knows it', () => {
      const rates = [comparisonRate({ todays: 1.0902 })];
      const made = decisions(costSheetDetail({ figures: costFigures({ rates }) }));

      expect(made.useTodaysRates(rates)).toBe(true);
      expect(made.input().rates).toEqual([{ currency: 'EUR', rate: null }]);
      expect(made.useTodaysRates([comparisonRate({ todays: null })])).toBe(false);
    });
  });

  describe('what the server says is wrong', () => {
    const items = [gasketCost(), valveCost(), boltCost()];

    /** The second charge that is sent is on the third line of the table. */
    function withAnEmptyLine() {
      const made = decisions(costSheetDetail({ figures: figuresWithItsOwn() }));
      made.form.controls.charges.push(chargeLine({ currency: 'USD' }));
      made.form.controls.charges.push(chargeLine({ chargeTypeId: INSURANCE.id, value: '5', currency: 'USD' }));
      made.form.controls.rates.controls['EUR'].controls.text.setValue('1.1');
      made.setTerms(valveCost(), { profitPercent: 5, charges: [CRATING] });
      return { made, sent: made.input() };
    }

    it('stands beside the box it is about, on the line the person sees it on', () => {
      const { made, sent } = withAnEmptyLine();

      expect(
        made.place(
          { 'charges[1].value': ['USD has two decimals.'], 'rates[0].rate': ['Enter a rate above zero.'], profitPercent: ['Enter 1000 or less.'], remarks: ['Too long.'] },
          sent,
          items,
        ),
      ).toEqual({ 'charges[2].value': ['USD has two decimals.'], 'rates.EUR.text': ['Enter a rate above zero.'], profitPercent: ['Enter 1000 or less.'], remarks: ['Too long.'] });
    });

    it('is a sentence for the alert when it has no box here: about one item, or about the charges as a whole', () => {
      const { made, sent } = withAnEmptyLine();

      expect(
        made.place({ 'items[0].charges[0].value': ['Enter an amount.'], 'items[0].profitPercent': ['Enter 0 or more.'], charges: ['A charge type is no longer available.'], 'charges[9].value': ['Odd.'] }, sent, items),
      ).toEqual({
        'Item 2': ['Item 2: Enter an amount.', 'Item 2: Enter 0 or more.'],
        'About charges': ['A charge type is no longer available.'],
        'About charges[9].value': ['Odd.'],
      });
    });

    it('can be said in sentences that say what they are about, each once', () => {
      const { made, sent } = withAnEmptyLine();

      expect(
        made.sentences(
          { 'charges[1].value': ['Enter an amount.'], 'items[0].charges[0].value': ['Enter an amount.'], 'rates[0].rate': ['Enter a rate above zero.'], profitPercent: ['Enter 0 or more.'], items: ['Enter 0 or more.'] },
          sent,
          items,
        ),
      ).toEqual(['Charge 3: Enter an amount.', 'Item 2: Enter an amount.', 'The rate of EUR: Enter a rate above zero.', 'Enter 0 or more.']);
    });
  });

  it('holds a charge of its own as it was entered, and not as what it comes to', () => {
    const made = decisions(costSheetDetail({ figures: figuresWithItsOwn({ charges: [crating()] }) }));

    expect(made.form.controls.charges.getRawValue()[0]).toMatchObject({ value: '50', currency: 'EUR' });
  });
});
