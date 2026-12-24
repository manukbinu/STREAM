import type { ChargeTypeChoice } from '../app/features/operations/charge-types/charge-type-models';
import type {
  CostCharge,
  CostFigures,
  CostItem,
  CostNote,
  CostSheetDetail,
  CostSheetRfqChoice,
  CostSheetSummary,
} from '../app/features/operations/cost-sheets/cost-sheet-models';
import type { RecordStep } from '../app/features/operations/record-parts/record-chain';
import { HANDELS, SUPPLIES, TRADING, comparisonRate } from './comparison';

/**
 * Cost sheets as the server describes them, with made-up suppliers and items. The ordinary one is the example of docs/adr/0070, made of the comparison of docs/adr/0069: 243 US dollars of shipping
 * for the whole RFQ and a profit of 10%. As in `comparison.ts` nothing is worked out here: a figure that depends on what a test is about is given with it.
 */
export const SHIPPING: ChargeTypeChoice = { id: 1, code: 'SHIP', name: 'Shipping' };
export const HANDLING: ChargeTypeChoice = { id: 2, code: 'HAND', name: 'Handling' };
export const INSURANCE: ChargeTypeChoice = { id: 4, code: 'INS', name: 'Insurance' };

export const costNote = (code: string, message: string): CostNote => ({ code, message });

/** A charge: 243 US dollars of shipping. */
export function costCharge(overrides: Partial<CostCharge> = {}): CostCharge {
  return { chargeTypeId: SHIPPING.id, chargeTypeName: SHIPPING.name, description: null, basis: 'amount', value: 243, currency: 'USD', decimals: 2, amount: 243, ...overrides };
}

/** 50 euros for a crate, which come to 53.51 US dollars. */
export const crating = (overrides: Partial<CostCharge> = {}): CostCharge =>
  costCharge({ chargeTypeId: HANDLING.id, chargeTypeName: HANDLING.name, description: 'Crating for sea freight', value: 50, currency: 'EUR', amount: 53.51, ...overrides });

const item = (number: number, overrides: Partial<CostItem>): CostItem => ({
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
  unitCode: 'EA',
  outcome: 'offered',
  supplierId: null,
  supplierCode: null,
  supplierName: null,
  unitCost: null,
  cost: null,
  notLowest: false,
  reason: null,
  deliveryDays: null,
  ownProfitPercent: null,
  ownCharges: [],
  ownChargesTotal: 0,
  sharedCharges: null,
  charges: null,
  profitPercent: 10,
  profit: null,
  unitPrice: null,
  amount: null,
  ...overrides,
});

/** The three items of the example, as they are costed. */
export const gasketCost = (overrides: Partial<CostItem> = {}): CostItem =>
  item(1, {
    description: 'Spiral gasket',
    manufacturerName: 'Flexa',
    partNumber: 'FG-4',
    specification: 'DN100 PN16',
    supplierId: TRADING,
    supplierCode: 'SED-S003',
    supplierName: 'Sample Trading FZE',
    unitCost: 13,
    cost: 130,
    deliveryDays: 14,
    sharedCharges: 13,
    charges: 13,
    profit: 14.3,
    unitPrice: 15.73,
    amount: 157.3,
    ...overrides,
  });

export const valveCost = (overrides: Partial<CostItem> = {}): CostItem =>
  item(2, {
    description: 'Ball valve 2"',
    quantity: 2,
    supplierId: SUPPLIES,
    supplierCode: 'SED-S008',
    supplierName: 'Example Supplies LLC',
    unitCost: 1100,
    cost: 2200,
    deliveryDays: 0,
    sharedCharges: 220,
    charges: 220,
    profit: 242,
    unitPrice: 1331,
    amount: 2662,
    ...overrides,
  });

export const boltCost = (overrides: Partial<CostItem> = {}): CostItem =>
  item(3, {
    description: 'Stud bolt M16',
    quantity: 50,
    supplierId: HANDELS,
    supplierCode: 'SED-S014',
    supplierName: 'Muster Handels GmbH',
    unitCost: 2,
    cost: 100,
    deliveryDays: 28,
    sharedCharges: 10,
    charges: 10,
    profit: 11,
    unitPrice: 2.42,
    amount: 121,
    ...overrides,
  });

/** The valve with a charge and a profit of its own. */
export const valveWithItsOwn = (overrides: Partial<CostItem> = {}): CostItem =>
  valveCost({
    ownCharges: [crating()],
    ownChargesTotal: 53.51,
    ownProfitPercent: 12.5,
    charges: 273.51,
    profitPercent: 12.5,
    profit: 309.19,
    unitPrice: 1391.35,
    amount: 2782.7,
    ...overrides,
  });

/** An item that nobody quotes: the customer is told so, and there is nothing to reckon with. */
export const costNotQuoted = (number: number, overrides: Partial<CostItem> = {}): CostItem => item(number, { outcome: 'not_quoted', profitPercent: null, ownChargesTotal: null, ...overrides });

export function costFigures(overrides: Partial<CostFigures> = {}): CostFigures {
  const items = overrides.items ?? [gasketCost(), valveCost(), boltCost()];
  return {
    currency: 'USD',
    decimals: 2,
    rates: [],
    profitPercent: 10,
    charges: [costCharge()],
    items,
    itemCount: items.length,
    offeredCount: items.filter((one) => one.outcome === 'offered').length,
    cost: 2430,
    chargesTotal: 243,
    profit: 267.3,
    total: 2940.3,
    problems: [],
    notes: [],
    stamp: 'stamp-1',
    ...overrides,
  };
}

/** The same with a charge in euros and a profit of its own for the valve. */
export const figuresWithItsOwn = (overrides: Partial<CostFigures> = {}): CostFigures =>
  costFigures({
    rates: [comparisonRate({ rate: 1.0702, todays: 1.0702 })],
    items: [gasketCost(), valveWithItsOwn(), boltCost()],
    chargesTotal: 296.51,
    profit: 334.49,
    total: 3061,
    ...overrides,
  });

/** As it is when it has just been made: there are costs, and nobody has entered a charge or the profit. */
export function newFigures(): CostFigures {
  const items = [gasketCost({ sharedCharges: 0, charges: 0 }), valveCost({ sharedCharges: 0, charges: 0 }), boltCost({ sharedCharges: 0, charges: 0 })];
  return costFigures({
    profitPercent: null,
    charges: [],
    items: items.map((one) => ({ ...one, profitPercent: null, profit: null, unitPrice: null, amount: null })),
    chargesTotal: 0,
    profit: null,
    total: null,
    problems: [costNote('profit', 'Enter the profit percentage, or 0 for none.')],
    stamp: 'stamp-0',
  });
}

/** From the RFQ to the cost sheet, as somebody is told of it who may see all three. */
export const costChain = (status = 'draft'): readonly RecordStep[] => [
  { kind: 'rfq', id: 7, number: 'RFQ-26-00001', status: 'approved' },
  { kind: 'price_comparison', id: 5, number: 'PC-26-00001', status: 'completed' },
  { kind: 'cost_sheet', id: 9, number: 'CS-26-00001', status },
];

export function costSheetDetail(overrides: Partial<CostSheetDetail> = {}): CostSheetDetail {
  const status = overrides.status ?? 'draft';
  return {
    id: 9,
    number: 'CS-26-00001',
    revision: 0,
    status,
    isChangeable: status === 'draft' || status === 'returned',
    rfqId: 7,
    rfqNumber: 'RFQ-26-00001',
    rfqTitle: 'Gaskets, valves and bolts',
    customerId: 2,
    customerCode: 'SED-C001',
    customerName: 'Example Gas Operations',
    customerRfqNumber: '6000158172',
    comparisonNumber: 'PC-26-00001',
    remarks: null,
    figures: costFigures(),
    approverRoleName: null,
    canApprove: false,
    returnReason: null,
    statusChangedAt: null,
    statusChangedByName: null,
    submittedAt: null,
    submittedByName: null,
    approvedAt: null,
    approvedByName: null,
    chain: costChain(status),
    createdAt: '2026-12-22T09:41:00+00:00',
    createdByName: 'Ada Lovelace',
    branchId: 1,
    branchName: 'Example Branch',
    isDeleted: false,
    version: 41,
    ...overrides,
  };
}

const submission = { submittedAt: '2026-12-23T08:15:00+00:00', submittedByName: 'Ada Lovelace', approverRoleName: 'Sales managers' };

/** One that waits for approval: what it says is what was kept when it was submitted. */
export const submittedCostSheet = (overrides: Partial<CostSheetDetail> = {}): CostSheetDetail =>
  costSheetDetail({
    status: 'submitted',
    ...submission,
    statusChangedAt: submission.submittedAt,
    statusChangedByName: submission.submittedByName,
    figures: costFigures({ stamp: '' }),
    version: 42,
    ...overrides,
  });

/** One that an approver sent back, which can be changed and submitted again. */
export const returnedCostSheet = (overrides: Partial<CostSheetDetail> = {}): CostSheetDetail =>
  costSheetDetail({
    status: 'returned',
    ...submission,
    returnReason: 'Ask Sample Trading for a better price first.',
    statusChangedAt: '2026-12-23T09:20:00+00:00',
    statusChangedByName: 'Grace Hopper',
    version: 43,
    ...overrides,
  });

export const approvedCostSheet = (overrides: Partial<CostSheetDetail> = {}): CostSheetDetail =>
  costSheetDetail({
    status: 'approved',
    ...submission,
    statusChangedAt: '2026-12-23T09:30:00+00:00',
    statusChangedByName: 'Grace Hopper',
    approvedAt: '2026-12-23T09:30:00+00:00',
    approvedByName: 'Grace Hopper',
    figures: costFigures({ stamp: '' }),
    version: 44,
    ...overrides,
  });

export function costSheetSummary(id: number, overrides: Partial<CostSheetSummary> = {}): CostSheetSummary {
  return {
    id,
    number: `CS-26-${String(id).padStart(5, '0')}`,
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
    cost: 2430,
    charges: 243,
    profit: 267.3,
    total: 2940.3,
    currency: 'USD',
    decimals: 2,
    createdAt: '2026-12-22T09:41:00+00:00',
    createdByName: 'Ada Lovelace',
    submittedAt: null,
    submittedByName: null,
    approvedAt: null,
    approvedByName: null,
    branchId: 1,
    branchName: 'Example Branch',
    isDeleted: false,
    version: 41,
    ...overrides,
  };
}

/** An RFQ whose prices have been compared and that nobody has made a cost sheet of yet. */
export function costSheetRfq(id: number, overrides: Partial<CostSheetRfqChoice> = {}): CostSheetRfqChoice {
  return {
    id,
    number: `RFQ-26-${String(id).padStart(5, '0')}`,
    title: 'Gaskets, valves and bolts',
    customerCode: 'SED-C001',
    customerName: 'Example Gas Operations',
    costSheetId: null,
    costSheetNumber: null,
    costSheetStatus: null,
    ...overrides,
  };
}
