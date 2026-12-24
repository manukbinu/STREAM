import { HANDELS, SUPPLIES, TRADING, comparisonFigures, comparisonOffer, gasket, unquoted } from '../../../../testing/comparison';
import {
  amountWords,
  comparisonStatus,
  countWords,
  deliveryWords,
  offerOf,
  ownPriceWords,
  priceWords,
  quantityWords,
  quotedCurrencies,
  totalWords,
} from './comparison-models';

const DOLLARS = { currency: 'USD', decimals: 2 };
const YEN = { currency: 'JPY', decimals: 0 };

describe('how a comparison is put into words', () => {
  it('writes an amount with the decimals of its currency', () => {
    expect(amountWords(2430, 2)).toBe('2,430.00');
    expect(amountWords(48900, 0)).toBe('48,900');
    expect(amountWords(1250.5, 3)).toBe('1,250.500');
    expect(totalWords(2430, DOLLARS)).toBe('USD 2,430.00');
    expect(totalWords(0, { currency: null, decimals: 2 })).toBe('0.00');
  });

  it('writes a price that is in the currency of the comparison as the supplier gave it', () => {
    expect(priceWords(13, { currency: 'USD' }, DOLLARS)).toBe('13.00');
    expect(priceWords(12.1234, { currency: 'USD' }, DOLLARS)).toBe('12.1234');
    expect(priceWords(0.0135, { currency: 'USD' }, DOLLARS)).toBe('0.0135');
    expect(priceWords(7900, { currency: 'JPY' }, YEN)).toBe('7,900');
  });

  it('writes a converted one with the decimals of the currency, and with four when it would otherwise be nothing', () => {
    expect(priceWords(13.89952, { currency: 'EUR' }, DOLLARS)).toBe('13.90');
    expect(priceWords(0.013499, { currency: 'EUR' }, DOLLARS)).toBe('0.0135');
    expect(priceWords(179.4889, { currency: 'EUR' }, YEN)).toBe('179');
    expect(priceWords(0, { currency: 'EUR' }, DOLLARS)).toBe('0.00');
  });

  it('says what the supplier wrote when that is not the price that is compared', () => {
    expect(ownPriceWords(comparisonOffer(HANDELS, 12.8, { currency: 'EUR', price: 13.9 }), DOLLARS)).toBe('EUR 12.80');
    expect(ownPriceWords(comparisonOffer(HANDELS, 7900, { currency: 'JPY', decimals: 0, price: 48.87 }), DOLLARS)).toBe('JPY 7,900');
    expect(ownPriceWords(comparisonOffer(TRADING, 13), DOLLARS)).toBeNull();
    // One that cannot be compared is only ever shown as it was written, also in the same currency, and without a currency when there is none.
    expect(ownPriceWords(comparisonOffer(TRADING, 13, { canBeSelected: false, price: null }), DOLLARS)).toBe('USD 13.00');
    expect(ownPriceWords(comparisonOffer(TRADING, 13, { currency: null, canBeSelected: false, price: null }), DOLLARS)).toBe('13.00');
    expect(ownPriceWords(comparisonOffer(TRADING, null), DOLLARS)).toBeNull();
  });

  it('names the currencies that are quoted in, each once', () => {
    expect(quotedCurrencies(comparisonFigures())).toEqual(['EUR', 'USD']);
    expect(quotedCurrencies(comparisonFigures({ items: [unquoted(1)] }))).toEqual([]);
  });

  it('says how much, how many and how long', () => {
    expect(quantityWords({ quantity: 1012.5, unitCode: 'M' })).toBe('1,012.5 M');
    expect(quantityWords({ quantity: 3, unitCode: null })).toBe('3');
    expect(countWords(8, 9)).toBe('8 of 9');
    expect([0, 1, 14].map(deliveryWords)).toEqual(['From stock', '1 day', '14 days']);
  });

  it('finds what a supplier says about an item, and nothing for one that was not asked for it', () => {
    expect(offerOf(gasket(), SUPPLIES)?.unitPrice).toBe(14.2);
    expect(offerOf(gasket(), 99)).toBeNull();
    expect(offerOf(gasket(), null)).toBeNull();
  });

  it('says where a comparison stands in words, and that it is deleted before anything else', () => {
    expect(comparisonStatus({ status: 'draft', isDeleted: false })).toEqual({ label: 'Draft', tone: 'neutral' });
    expect(comparisonStatus({ status: 'completed', isDeleted: false })).toEqual({ label: 'Completed', tone: 'success' });
    expect(comparisonStatus({ status: 'completed', isDeleted: true })).toEqual({ label: 'Deleted', tone: 'neutral' });
  });
});
