import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { pricedLine, quotationLine } from '../../../../testing/quotation';
import { QUOTATION_MESSAGES, answerGroup, answerRow, answerTextsOf, answersOf, pricedCount, rowAmount, typedTotals } from './quotation-answers';

describe('the answers of an item', () => {
  it('start as what the supplier said, as text', () => {
    expect(answerTextsOf(pricedLine(1, { countryOfOrigin: 'Italy', offeredPartNumber: 'X-1', remarks: 'Ex stock' }))).toEqual({
      unitPrice: '12.5',
      currency: 'USD',
      deliveryDays: '30',
      countryOfOrigin: 'Italy',
      offeredManufacturer: '',
      offeredPartNumber: 'X-1',
      remarks: 'Ex stock',
    });
  });

  it('are sent as numbers and words, what is empty as nothing', () => {
    const { answers } = answerRow(quotationLine(1), 'USD');
    answers.patchValue({ unitPrice: '1,250.50', currency: 'eur', deliveryDays: '14', remarks: '  Ex stock ' });

    expect(answersOf(answers)).toEqual({
      unitPrice: 1250.5,
      currency: 'EUR',
      deliveryDays: 14,
      countryOfOrigin: null,
      offeredManufacturer: null,
      offeredPartNumber: null,
      remarks: 'Ex stock',
    });
  });

  it('have the currency that was asked for beside a price that is typed, unless there is one', () => {
    const { answers } = answerRow(quotationLine(1), 'USD');
    answers.controls.unitPrice.setValue('5');
    expect(answers.controls.currency.value).toBe('USD');

    // Somebody who clears it means it: it does not come back with the next digit.
    answers.controls.currency.setValue('');
    answers.controls.unitPrice.setValue('55');
    expect(answers.controls.currency.value).toBe('');

    const other = answerRow(quotationLine(1), 'USD').answers;
    other.controls.currency.setValue('EUR');
    other.controls.unitPrice.setValue('5');
    expect(other.controls.currency.value).toBe('EUR');
  });

  it('do not send a currency that has no price', () => {
    const { answers } = answerRow(quotationLine(1), 'USD');
    answers.controls.currency.setValue('USD');

    expect(answersOf(answers).currency).toBeNull();
  });

  it('write a currency in capitals', () => {
    const { answers } = answerRow(quotationLine(1), null);
    answers.controls.currency.setValue('usd');

    expect(answers.controls.currency.value).toBe('USD');
  });

  it.each([
    ['unitPrice', '12,5', 'price'],
    ['currency', 'US', 'currency'],
    ['deliveryDays', '2 weeks', 'deliveryDays'],
  ] as const)('say beside %s that %j will not do', (name, typed, error) => {
    const group = answerGroup(answerTextsOf(quotationLine(1)), null);
    group.controls[name].setValue(typed);

    expect(group.controls[name].hasError(error)).toBe(true);
    expect(QUOTATION_MESSAGES[error]?.(true, { label: undefined })).toMatch(/^(Enter|Three)/);
  });
});

describe('what the typed prices come to', () => {
  it('follows what is typed, item by item and in all', () => {
    TestBed.runInInjectionContext(() => {
      const rows = signal([answerRow(pricedLine(1), 'USD'), answerRow(quotationLine(2), 'USD')]);
      const totals = typedTotals(rows);
      expect(rows().map(rowAmount)).toEqual([125, null]);
      expect(totals()).toEqual([{ currency: 'USD', amount: 125 }]);
      expect(pricedCount(rows())).toBe(1);

      rows()[1].answers.patchValue({ unitPrice: '2', currency: 'eur' });

      expect(rows().map(rowAmount)).toEqual([125, 40]);
      expect(totals()).toEqual([
        { currency: 'USD', amount: 125 },
        { currency: 'EUR', amount: 40 },
      ]);
      expect(pricedCount(rows())).toBe(2);
    });
  });
});
