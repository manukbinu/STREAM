import { quotationLine, quotationVersion } from '../../../../testing/quotation';
import {
  MAX_DELIVERY_DAYS,
  amountOf,
  formatAmount,
  itemWords,
  latestVersion,
  moment,
  money,
  parseDays,
  parsePrice,
  parseQuantity,
  quantityOf,
  quotationStatus,
  supplierOf,
  totalWords,
  totalsOf,
  versionName,
  versionOf,
  versionSending,
  type QuotationSending,
  type QuotationStatus,
} from './quotation-models';

describe('how a quotation is said', () => {
  it.each([
    ['new', 'New'],
    ['checked', 'Checked'],
    ['revision_asked', 'Revision asked'],
    ['supplier_to_choose', 'Supplier to choose'],
  ] as const)('says the status %s as "%s"', (status, label) => {
    expect(quotationStatus({ status, isDeleted: false }).label).toBe(label);
  });

  it('says that it is deleted, whatever it was, and shows a status it does not know as the server wrote it', () => {
    expect(quotationStatus({ status: 'new', isDeleted: true })).toEqual({ label: 'Deleted', tone: 'neutral' });
    expect(quotationStatus({ status: 'on_hold' as QuotationStatus, isDeleted: false }).label).toBe('on_hold');
  });

  it('names a version in one way', () => {
    expect([0, 1, 12].map(versionName)).toEqual(['Original', 'Revision 1', 'Revision 12']);
  });

  it.each([
    [1, 'recorded', 'Recorded, not sent'],
    [0, 'recorded', 'Not sent from here'],
    [1, 'not_sent', 'Not sent yet'],
    [1, 'sending', 'Sending'],
    [0, 'sent', 'Sent'],
    [1, 'failed', 'Not sent: it failed'],
    [0, 'undelivered', 'Could not be delivered'],
  ] as readonly (readonly [number, QuotationSending, string])[])('says where the asking of version %i that is %s stands: %s', (number, sending, label) => {
    expect(versionSending({ number, sending }).label).toBe(label);
  });

  it('names a supplier by its ID and name, and nobody while it is still to be chosen', () => {
    expect(supplierOf({ supplierCode: 'SED-S003', supplierName: 'Example Supplies LLC' })).toBe('SED-S003 · Example Supplies LLC');
    expect(supplierOf({ supplierCode: null, supplierName: null })).toBeNull();
  });

  it('writes a moment short, in the person\'s own time, and one it cannot read as it came', () => {
    expect(moment('2026-12-14T08:15:00+00:00')).toMatch(/^1[34] Dec 2026, \d\d:15$/);
    expect(moment('soon')).toBe('soon');
  });

  it('writes amounts as the printed list does: a comma for every thousand, at least two decimals and at most four', () => {
    expect([1250.5, 0.0125, 1_000_000, 12.34567].map(formatAmount)).toEqual(['1,250.50', '0.0125', '1,000,000.00', '12.3457']);
    expect(money(1250.5, 'USD')).toBe('1,250.50 USD');
    expect(money(1250.5, null)).toBe('1,250.50');
    expect(totalWords([{ currency: 'USD', amount: 10 }, { currency: null, amount: 2 }])).toEqual(['10.00 USD', '2.00']);
  });

  it('writes a quantity with its unit, and items by their numbers', () => {
    expect(quantityOf(quotationLine(1))).toBe('10 EA');
    expect(quantityOf(quotationLine(1, { quantity: 2.5, unitCode: null }))).toBe('2.5');
    expect([[3], [3, 5], [1, 2, 9]].map(itemWords)).toEqual(['item 3', 'items 3 and 5', 'items 1, 2 and 9']);
  });

  it('finds a version by its number, and the latest one when there is none by that number', () => {
    const quotation = { versions: [quotationVersion(0), quotationVersion(1)] };

    expect(latestVersion(quotation).number).toBe(1);
    expect(versionOf(quotation, 0).number).toBe(0);
    expect(versionOf(quotation, 7).number).toBe(1);
  });
});

describe('numbers as they are typed', () => {
  it.each([
    ['1250.5', 1250.5],
    [' 1,250.50 ', 1250.5],
    ['1,234,567.8901', 1234567.8901],
    ['0', 0],
    ['0.0125', 0.0125],
  ])('reads the price %j', (text, price) => {
    expect(parsePrice(text)).toBe(price);
  });

  // A decimal comma is not guessed: "1,25" may be 125 or 1.25.
  it.each(['', '1,25', '12,34.5', '1.23456', 'USD 5', '-1', '1e5', '1234567890123'])('does not read %j as a price', (text) => {
    expect(parsePrice(text)).toBeNull();
  });

  it('reads whole days up to the most the server takes', () => {
    expect(['0', ' 30 ', String(MAX_DELIVERY_DAYS)].map(parseDays)).toEqual([0, 30, MAX_DELIVERY_DAYS]);
    expect(['', '1.5', '-1', String(MAX_DELIVERY_DAYS + 1), '30 days'].map(parseDays)).toEqual([null, null, null, null, null]);
  });

  it('reads a quantity above zero with at most three decimals', () => {
    expect(['1', '12.5', '0.001'].map(parseQuantity)).toEqual([1, 12.5, 0.001]);
    expect(['', '0', '1.2345', '1,000', '-3'].map(parseQuantity)).toEqual([null, null, null, null, null]);
  });
});

describe('what prices come to', () => {
  it('is without what a computer makes of a decimal', () => {
    expect(amountOf(0.1, 3)).toBe(0.3);
    expect(amountOf(1.005, 100)).toBe(100.5);
  });

  it('is told by currency, in the order they are met, without the items that have no price', () => {
    expect(
      totalsOf([
        { price: 0.1, currency: 'USD', quantity: 1 },
        { price: null, currency: 'EUR', quantity: 5 },
        { price: 2, currency: 'AED', quantity: 10 },
        { price: 0.2, currency: 'USD', quantity: 1 },
        { price: 4, currency: null, quantity: 1 },
      ]),
    ).toEqual([
      { currency: 'USD', amount: 0.3 },
      { currency: 'AED', amount: 20 },
      { currency: null, amount: 4 },
    ]);
  });
});
