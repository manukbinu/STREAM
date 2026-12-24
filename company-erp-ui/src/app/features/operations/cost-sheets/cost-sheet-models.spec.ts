import { costCharge, crating } from '../../../../testing/cost-sheet';
import { chargeName, chargeValueWords, costSheetStatus, parseAmount, parsePercent, percentWords, unitCostWords, unitPriceWords } from './cost-sheet-models';

const DOLLARS = { decimals: 2 };
const YEN = { decimals: 0 };
const DINARS = { decimals: 3 };

describe('how a cost sheet is put into words', () => {
  it('writes a percentage without decimals it does not have', () => {
    expect([10, 7.5, 0, 12.125].map(percentWords)).toEqual(['10%', '7.5%', '0%', '12.125%']);
  });

  it('writes what a unit costs with the decimals of the currency, and with up to four when the supplier gave more', () => {
    expect(unitCostWords(1100, DOLLARS)).toBe('1,100.00');
    expect(unitCostWords(12.1234, DOLLARS)).toBe('12.1234');
    expect(unitCostWords(0.0135, DOLLARS)).toBe('0.0135');
    expect(unitCostWords(7900, YEN)).toBe('7,900');
  });

  it('writes what the customer is asked for a unit with the decimals of the currency, and with four below 1', () => {
    expect(unitPriceWords(15.73, DOLLARS)).toBe('15.73');
    expect(unitPriceWords(1331, DOLLARS)).toBe('1,331.00');
    expect(unitPriceWords(0.0135, DOLLARS)).toBe('0.0135');
    expect(unitPriceWords(0.5, DOLLARS)).toBe('0.5000');
    expect(unitPriceWords(0, DOLLARS)).toBe('0.00');
    expect(unitPriceWords(1.25, DINARS)).toBe('1.250');
    expect(unitPriceWords(0.4, YEN)).toBe('0.4000');
  });

  it('says of a charge what was entered, and what it is for', () => {
    expect(chargeValueWords(costCharge())).toBe('USD 243.00');
    expect(chargeValueWords(costCharge({ value: 24300, currency: 'JPY', decimals: 0 }))).toBe('JPY 24,300');
    expect(chargeValueWords(costCharge({ basis: 'percentage', value: 7.5, currency: null }))).toBe('7.5% of the cost');
    expect(chargeName(costCharge())).toBe('Shipping');
    expect(chargeName(crating())).toBe('Handling, Crating for sea freight');
  });

  it('says where a cost sheet stands, and that it is deleted before anything else', () => {
    expect((['draft', 'submitted', 'returned', 'approved'] as const).map((status) => costSheetStatus({ status, isDeleted: false }))).toEqual([
      { label: 'Draft', tone: 'neutral' },
      { label: 'Waiting for approval', tone: 'info' },
      { label: 'Returned', tone: 'warning' },
      { label: 'Approved', tone: 'success' },
    ]);
    expect(costSheetStatus({ status: 'approved', isDeleted: true })).toEqual({ label: 'Deleted', tone: 'neutral' });
  });
});

describe('numbers as they are typed', () => {
  it('reads an amount, with or without a comma for every thousand', () => {
    expect(['243', ' 1250.5 ', '1,250.50', '1,250,000', '0', '0.125'].map(parseAmount)).toEqual([243, 1250.5, 1250.5, 1250000, 0, 0.125]);
  });

  it('takes nothing for an amount that it would have to guess at: a decimal comma, a currency, too many decimals', () => {
    for (const typed of ['', 'ten', '1.250,50', '12,5', '1,25', '1250,50', '-5', '+5', '1e3', '.5', '5.', '1.2345', 'USD 5', '12,34,567', '1234567890123']) {
      expect(parseAmount(typed), typed).toBeNull();
    }
  });

  it('reads a percentage with or without its sign, up to the most the server takes', () => {
    expect(['10', '7.5 %', '12.125%', ' 0 ', '1000'].map(parsePercent)).toEqual([10, 7.5, 12.125, 0, 1000]);
    for (const typed of ['', '%', '-1', '7,5', '1000.5', '1001', '7.1234', 'ten', '1e2']) {
      expect(parsePercent(typed), typed).toBeNull();
    }
  });
});
