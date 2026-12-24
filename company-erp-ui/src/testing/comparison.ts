import type {
  ComparisonDetail,
  ComparisonFigures,
  ComparisonItem,
  ComparisonNote,
  ComparisonOffer,
  ComparisonRfqChoice,
  ComparisonSummary,
  ComparisonSupplier,
} from '../app/features/operations/price-comparisons/comparison-models';
import type { ExchangeRate } from '../app/features/operations/record-parts/exchange-rates';

/**
 * Price comparisons as the server describes them, with made-up suppliers and items. The ordinary one is the example of docs/adr/0069: three suppliers, three items, each supplier the lowest for one
 * of them, the third quoting its gasket in euros and the valve not at all. What a test is about is given as overrides; a figure that depends on it is given too, because nothing is worked out here
 * either.
 */
export const TRADING = 3;
export const SUPPLIES = 8;
export const HANDELS = 14;

export const comparisonNote = (code: string, message: string, blocks = false): ComparisonNote => ({ code, message, blocks });

export function comparisonRate(overrides: Partial<ExchangeRate> = {}): ExchangeRate {
  return { currency: 'EUR', rate: 1.0859, byHand: false, asOf: '2026-12-22T10:00:00+00:00', todays: 1.0859, ...overrides };
}

export function comparisonSupplier(supplierId: number, overrides: Partial<ComparisonSupplier> = {}): ComparisonSupplier {
  const names: Readonly<Record<number, string>> = { [TRADING]: 'Sample Trading FZE', [SUPPLIES]: 'Example Supplies LLC', [HANDELS]: 'Muster Handels GmbH' };
  return {
    supplierId,
    code: `SED-S${String(supplierId).padStart(3, '0')}`,
    name: names[supplierId] ?? `Supplier ${supplierId}`,
    quotationId: 100 + supplierId,
    quotationNumber: `SQ-26-${String(supplierId).padStart(5, '0')}`,
    version: 0,
    validUntil: null,
    deliveryTerms: null,
    remarks: null,
    itemsPriced: 3,
    total: 0,
    notes: [],
    ...overrides,
  };
}

/** What a supplier says about an item: `price` in US dollars, in 14 days; null when it gave none. */
export function comparisonOffer(supplierId: number, price: number | null, overrides: Partial<ComparisonOffer> = {}): ComparisonOffer {
  return {
    supplierId,
    version: 0,
    unitPrice: price,
    currency: price === null ? null : 'USD',
    decimals: 2,
    rate: price === null ? null : 1,
    price,
    amount: price,
    deliveryDays: price === null ? null : 14,
    validUntil: null,
    countryOfOrigin: null,
    offeredManufacturer: null,
    offeredPartNumber: null,
    remarks: null,
    isLowest: false,
    canBeSelected: price !== null,
    notes: [],
    ...overrides,
  };
}

/** An item of the RFQ, with the lowest of `offers` (the one that says it is) selected. */
export function comparisonItem(number: number, offers: readonly ComparisonOffer[], overrides: Partial<ComparisonItem> = {}): ComparisonItem {
  const lowest = offers.find((offer) => offer.isLowest)?.supplierId ?? null;
  return {
    key: `rfq-${100 + number}`,
    number,
    customerLineReference: `${number}0`,
    customerMaterialNumber: null,
    itemId: 40 + number,
    itemCode: `SED-I00${number}`,
    description: `Item ${number}`,
    specification: null,
    manufacturerName: null,
    partNumber: null,
    requiredDate: null,
    quantity: 10,
    unitId: 7,
    unitCode: 'EA',
    choice: 'lowest',
    chosenSupplierId: null,
    reason: null,
    lowestSupplierId: lowest,
    selectedSupplierId: lowest,
    outcome: lowest === null ? null : 'offered',
    needsReason: false,
    isAdded: false,
    offers,
    ...overrides,
  };
}

/** The three items of the example. The gasket is the lowest from Sample Trading, the valve from Example Supplies, the bolt from Muster Handels. */
export const gasket = (overrides: Partial<ComparisonItem> = {}): ComparisonItem =>
  comparisonItem(
    1,
    [
      comparisonOffer(TRADING, 13, { amount: 130, isLowest: true }),
      comparisonOffer(SUPPLIES, 14.2, { amount: 142, deliveryDays: 0 }),
      comparisonOffer(HANDELS, 12.8, { currency: 'EUR', rate: 1.0859, price: 13.89952, amount: 139 }),
    ],
    { description: 'Spiral gasket', manufacturerName: 'Flexa', partNumber: 'FG-4', specification: 'DN100 PN16', ...overrides },
  );

export const valve = (overrides: Partial<ComparisonItem> = {}): ComparisonItem =>
  comparisonItem(2, [comparisonOffer(TRADING, 1180, { amount: 2360 }), comparisonOffer(SUPPLIES, 1100, { amount: 2200, isLowest: true }), comparisonOffer(HANDELS, null)], {
    description: 'Ball valve 2"',
    quantity: 2,
    ...overrides,
  });

export const bolt = (overrides: Partial<ComparisonItem> = {}): ComparisonItem =>
  comparisonItem(3, [comparisonOffer(TRADING, 2.1, { amount: 105 }), comparisonOffer(SUPPLIES, 2.35, { amount: 117.5 }), comparisonOffer(HANDELS, 2, { amount: 100, isLowest: true })], {
    description: 'Stud bolt M16',
    quantity: 50,
    ...overrides,
  });

/** An item that nobody has a price for: it is said to be not quoted without anybody saying so. */
export const unquoted = (number: number, overrides: Partial<ComparisonItem> = {}): ComparisonItem =>
  comparisonItem(number, [comparisonOffer(TRADING, null), comparisonOffer(SUPPLIES, null), comparisonOffer(HANDELS, null)], { outcome: 'not_quoted', ...overrides });

export function comparisonFigures(overrides: Partial<ComparisonFigures> = {}): ComparisonFigures {
  const items = overrides.items ?? [gasket(), valve(), bolt()];
  return {
    currency: 'USD',
    decimals: 2,
    rates: [comparisonRate()],
    suppliers: [comparisonSupplier(TRADING, { total: 2595 }), comparisonSupplier(SUPPLIES, { total: 2459.5 }), comparisonSupplier(HANDELS, { itemsPriced: 2, total: 239 })],
    withoutPrices: [],
    items,
    itemCount: items.length,
    offeredCount: items.filter((item) => item.outcome === 'offered').length,
    selectedTotal: 2430,
    problems: [],
    toConfirm: [],
    stamp: 'stamp-1',
    ...overrides,
  };
}

/** The same before the currency is chosen: every price stands as the supplier wrote it, nothing is compared and nothing selected. */
export function figuresWithoutCurrency(): ComparisonFigures {
  const items = comparisonFigures().items.map((item) => ({
    ...item,
    lowestSupplierId: null,
    selectedSupplierId: null,
    outcome: null,
    offers: item.offers.map((offer) => ({
      ...offer,
      rate: null,
      price: null,
      amount: null,
      isLowest: false,
      canBeSelected: false,
      notes: offer.unitPrice === null ? [] : [comparisonNote('currency_to_choose', 'Choose the currency of the comparison.', true)],
    })),
  }));
  return comparisonFigures({
    currency: null,
    rates: [],
    suppliers: comparisonFigures().suppliers.map((supplier) => ({ ...supplier, itemsPriced: 0, total: 0 })),
    items,
    offeredCount: 0,
    selectedTotal: null,
    problems: [comparisonNote('currency', 'Choose the currency of the comparison.')],
    stamp: 'stamp-0',
  });
}

export function comparisonDetail(overrides: Partial<ComparisonDetail> = {}): ComparisonDetail {
  return {
    id: 5,
    number: 'PC-26-00001',
    revision: 0,
    status: 'draft',
    rfqId: 7,
    rfqNumber: 'RFQ-26-00001',
    rfqTitle: 'Gaskets, valves and bolts',
    customerId: 2,
    customerCode: 'SED-C001',
    customerName: 'Example Gas Operations',
    customerRfqNumber: '6000158172',
    remarks: null,
    figures: comparisonFigures(),
    chain: [],
    createdAt: '2026-12-22T09:41:00+00:00',
    createdByName: 'Ada Lovelace',
    completedAt: null,
    completedByName: null,
    branchId: 1,
    branchName: 'Example Branch',
    isDeleted: false,
    version: 31,
    ...overrides,
  };
}

/** One that is completed: it stays as it is until somebody changes it again. */
export const completedComparison = (overrides: Partial<ComparisonDetail> = {}): ComparisonDetail =>
  comparisonDetail({ status: 'completed', completedAt: '2026-12-23T08:15:00+00:00', completedByName: 'Grace Hopper', version: 32, ...overrides });

export function comparisonSummary(id: number, overrides: Partial<ComparisonSummary> = {}): ComparisonSummary {
  return {
    id,
    number: `PC-26-${String(id).padStart(5, '0')}`,
    revision: 0,
    rfqId: 7,
    rfqNumber: 'RFQ-26-00001',
    rfqTitle: 'Gaskets, valves and bolts',
    customerId: 2,
    customerCode: 'SED-C001',
    customerName: 'Example Gas Operations',
    status: 'draft',
    itemCount: 3,
    offeredCount: 3,
    selectedTotal: 2430,
    currency: 'USD',
    decimals: 2,
    createdAt: '2026-12-22T09:41:00+00:00',
    createdByName: 'Ada Lovelace',
    completedAt: null,
    completedByName: null,
    branchId: 1,
    branchName: 'Example Branch',
    isDeleted: false,
    version: 31,
    ...overrides,
  };
}

/** An RFQ that three suppliers have given prices for and nobody has compared yet. */
export function comparisonRfq(id: number, overrides: Partial<ComparisonRfqChoice> = {}): ComparisonRfqChoice {
  return {
    id,
    number: `RFQ-26-${String(id).padStart(5, '0')}`,
    title: 'Gaskets, valves and bolts',
    customerCode: 'SED-C001',
    customerName: 'Example Gas Operations',
    suppliersWithPrices: 3,
    comparisonId: null,
    comparisonNumber: null,
    comparisonStatus: null,
    ...overrides,
  };
}
