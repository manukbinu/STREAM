import type { StatusTone } from '@erp/ui';
import type { ExchangeRate, ExchangeRateInput } from '../record-parts/exchange-rates';
import type { RecordStep } from '../record-parts/record-chain';
import type { RecordVersion } from '../record-parts/version-choice';

/**
 * What the customer is asked for the items of an RFQ, as `/api/v1/operations/cost-sheets` describes it (docs/adr/0070): the prices of the selected suppliers, the charges and the profit. Every figure
 * is worked out by the server, also while a person is still trying things out: the screens show what they are told and add nothing up. It is for the company's own people; a supplier is shown by its
 * ID and name, and no address or number of it is ever here.
 */

/** The last two are how its proposal ended: the cost sheet is locked with it. */
export type CostSheetStatus = 'draft' | 'submitted' | 'returned' | 'approved' | 'finalised' | 'not_accepted';

/** How a charge is reckoned: an amount of money, or a percentage of what the suppliers ask. */
export type ChargeBasis = 'amount' | 'percentage';

/** What becomes of an item: it has a price for the customer, or is told to them as not quoted. */
export type CostOutcome = 'offered' | 'not_quoted';

/** One cost sheet in the list. The figures of one that can be changed are what the price comparison says now; those of a submitted or approved one are what was kept. */
export interface CostSheetSummary {
  readonly id: number;
  readonly number: string;
  /** The number of the latest version: 0 for the original. */
  readonly revision: number;
  readonly rfqId: number;
  readonly rfqNumber: string;
  readonly rfqTitle: string | null;
  readonly customerId: number;
  readonly customerCode: string;
  readonly customerName: string;
  readonly status: CostSheetStatus;
  /** How many items there are, without the ones the comparison leaves out, and how many of them have a price. */
  readonly itemCount: number;
  readonly offeredCount: number;
  readonly cost: number | null;
  /** Null while an exchange rate is missing. */
  readonly charges: number | null;
  /** Null, like the total, while nobody has entered the profit percentage. */
  readonly profit: number | null;
  readonly total: number | null;
  readonly currency: string | null;
  /** How many decimals an amount of the currency is written with. */
  readonly decimals: number;
  readonly createdAt: string;
  readonly createdByName: string;
  readonly submittedAt: string | null;
  readonly submittedByName: string | null;
  readonly approvedAt: string | null;
  readonly approvedByName: string | null;
  readonly branchId: number;
  readonly branchName: string;
  readonly isDeleted: boolean;
  readonly version: number;
}

/** Something a person is told: words of the server that they can act on. */
export interface CostNote {
  readonly code: string;
  readonly message: string;
}

/** One charge, with what it comes to. */
export interface CostCharge {
  readonly chargeTypeId: number;
  readonly chargeTypeName: string;
  readonly description: string | null;
  readonly basis: ChargeBasis;
  /** The amount in `currency`, or the percentage of the cost. */
  readonly value: number;
  /** Null for a percentage. */
  readonly currency: string | null;
  /** How many decimals an amount of `currency` is written with. */
  readonly decimals: number;
  /** What it comes to in the currency of the sheet; null when nobody knows the rate, or when it is for an item that is not offered. */
  readonly amount: number | null;
}

/** One item: what it costs, what comes on top, and what the customer is asked for it. Cost, charges and profit always add up to the amount. */
export interface CostItem {
  /** What an answer names it by. It does not change. */
  readonly key: string;
  readonly number: number;
  readonly customerLineReference: string | null;
  readonly customerMaterialNumber: string | null;
  readonly itemId: number | null;
  readonly itemCode: string | null;
  readonly description: string;
  readonly specification: string | null;
  readonly manufacturerName: string | null;
  readonly partNumber: string | null;
  readonly requiredDate: string | null;
  readonly quantity: number;
  readonly unitCode: string | null;
  /** Null while the price comparison is being changed and has still to decide. */
  readonly outcome: CostOutcome | null;
  readonly supplierId: number | null;
  readonly supplierCode: string | null;
  readonly supplierName: string | null;
  /** The selected supplier's unit price in the currency of the sheet. */
  readonly unitCost: number | null;
  readonly cost: number | null;
  /** Another supplier has a lower price and was not selected; `reason` says why. */
  readonly notLowest: boolean;
  readonly reason: string | null;
  readonly deliveryDays: number | null;
  /** The profit percentage that was set for this item alone; null when it takes the one of the sheet. */
  readonly ownProfitPercent: number | null;
  /** The charges for this item alone, and what they come to together. */
  readonly ownCharges: readonly CostCharge[];
  readonly ownChargesTotal: number | null;
  /** Its share of the charges for the whole RFQ. */
  readonly sharedCharges: number | null;
  /** The two together. */
  readonly charges: number | null;
  /** The percentage that is reckoned with: its own, or the one of the sheet. */
  readonly profitPercent: number | null;
  readonly profit: number | null;
  readonly unitPrice: number | null;
  readonly amount: number | null;
  /** What the customer was asked for it in the version before; none in the original, or when that was in another currency. */
  readonly previousUnitPrice?: number | null;
}

/** Everything that is worked out: of what is saved, or of what a person is trying out. */
export interface CostFigures {
  /** The currency of the price comparison. */
  readonly currency: string | null;
  readonly decimals: number;
  /** What the other currencies the charges are in are worth in it. */
  readonly rates: readonly ExchangeRate[];
  /** The profit on cost and charges; null while nobody has entered it. */
  readonly profitPercent: number | null;
  /** The charges for the whole RFQ, which are shared over the items by what those cost. */
  readonly charges: readonly CostCharge[];
  readonly items: readonly CostItem[];
  readonly itemCount: number;
  readonly offeredCount: number;
  readonly cost: number | null;
  /** All charges, with those for single items; null while an exchange rate is missing. */
  readonly chargesTotal: number | null;
  readonly profit: number | null;
  /** What the customer is asked; null, like the profit, while it cannot be told. */
  readonly total: number | null;
  /** What has to be put right before the sheet can be submitted. */
  readonly problems: readonly CostNote[];
  /** What whoever approves it should know; of a submitted or approved one, what they were told. */
  readonly notes: readonly CostNote[];
  /** Another one as soon as the comparison says anything else: it goes back when the sheet is submitted, so that nobody submits costs they have not seen. */
  readonly stamp: string;
}

export interface CostSheetDetail {
  readonly id: number;
  readonly number: string;
  /** The number of the version that is shown: the one that was asked for, or the latest. */
  readonly revision: number;
  readonly latestRevision?: number;
  /** All of them, the latest first. */
  readonly versions?: readonly RecordVersion[];
  readonly status: CostSheetStatus;
  /** It can be changed as it is: a draft, or one that was sent back. */
  readonly isChangeable: boolean;
  readonly rfqId: number;
  readonly rfqNumber: string;
  readonly rfqTitle: string | null;
  readonly customerId: number;
  readonly customerCode: string;
  readonly customerName: string;
  readonly customerRfqNumber: string | null;
  readonly comparisonNumber: string;
  readonly remarks: string | null;
  readonly figures: CostFigures;
  /** The role whose members approve it, as it was when it was submitted. */
  readonly approverRoleName: string | null;
  /** The person may approve or return it now: it is waiting, and they hold that role. */
  readonly canApprove: boolean;
  /** Why an approver sent it back; null unless it was returned. */
  readonly returnReason: string | null;
  /** When it was last submitted, approved, returned or taken back, and by whom. */
  readonly statusChangedAt: string | null;
  readonly statusChangedByName: string | null;
  readonly submittedAt: string | null;
  readonly submittedByName: string | null;
  readonly approvedAt: string | null;
  readonly approvedByName: string | null;
  /** The RFQ and what was made from it, this one with them, as far as the person may see them. */
  readonly chain: readonly RecordStep[];
  readonly createdAt: string;
  readonly createdByName: string;
  readonly branchId: number;
  readonly branchName: string;
  readonly isDeleted: boolean;
  readonly version: number;
}

/** An RFQ a cost sheet can be made for, or the one it already has: an RFQ has one. */
export interface CostSheetRfqChoice {
  readonly id: number;
  readonly number: string;
  readonly title: string | null;
  readonly customerCode: string;
  readonly customerName: string;
  readonly costSheetId: number | null;
  readonly costSheetNumber: string | null;
  readonly costSheetStatus: CostSheetStatus | null;
}

// --- what a person puts in ------------------------------------------------------------------------------------------------------------

export interface AddCostSheetInput {
  readonly rfqId: number;
}

export interface CostChargeInput {
  readonly chargeTypeId: number;
  readonly description: string | null;
  readonly basis: ChargeBasis;
  readonly value: number;
  /** Null for a percentage. */
  readonly currency: string | null;
}

/** What is set for one item alone, as a whole. */
export interface CostItemInput {
  readonly key: string;
  readonly profitPercent: number | null;
  readonly charges: readonly CostChargeInput[];
}

/** The same for all three: to see what comes of it, to save it, and to submit the sheet with it. The charges are the whole list; an item that is left out stays as it is saved. */
export interface CostSheetInput {
  readonly profitPercent: number | null;
  readonly charges: readonly CostChargeInput[];
  readonly items: readonly CostItemInput[];
  readonly rates: readonly ExchangeRateInput[];
  readonly remarks: string | null;
}

export interface SaveCostSheetInput extends CostSheetInput {
  readonly version: number;
}

export interface SubmitCostSheetInput extends SaveCostSheetInput {
  /** Of the figures the person was looking at. */
  readonly stamp: string;
}

// --- the limits the server holds it to -------------------------------------------------------------------------------------------------

export const MAX_COST_REMARKS = 2000;
export const MAX_CHARGES = 50;
export const MAX_CHARGE_DESCRIPTION = 200;
export const MAX_RETURN_REASON = 500;
export const MAX_PERCENT = 1000;

// --- how it is said --------------------------------------------------------------------------------------------------------------------

export const COST_SHEET_STATUSES: Readonly<Record<CostSheetStatus, { readonly label: string; readonly tone: StatusTone }>> = {
  draft: { label: 'Draft', tone: 'neutral' },
  submitted: { label: 'Waiting for approval', tone: 'info' },
  returned: { label: 'Returned', tone: 'warning' },
  approved: { label: 'Approved', tone: 'success' },
  finalised: { label: 'Finalised', tone: 'success' },
  not_accepted: { label: 'Not accepted', tone: 'danger' },
};

/** What a badge says of where a cost sheet stands: in words and a tone, never colour alone. */
export function costSheetStatus(sheet: { readonly status: CostSheetStatus; readonly isDeleted: boolean }): { readonly label: string; readonly tone: StatusTone } {
  return sheet.isDeleted ? { label: 'Deleted', tone: 'neutral' } : (COST_SHEET_STATUSES[sheet.status] ?? { label: sheet.status, tone: 'neutral' });
}

/** The most decimals a unit cost is written with, and those of a unit price below 1. */
const PRICE_DIGITS = 4;

const written = (value: number, least: number, most: number): string => new Intl.NumberFormat('en-US', { minimumFractionDigits: least, maximumFractionDigits: most }).format(value);

/** "10%", "7.5%". */
export const percentWords = (percent: number): string => `${written(percent, 0, 3)}%`;

/** What one unit costs, as the printed page writes it: with the decimals of the currency, and up to four when the supplier gave more. */
export const unitCostWords = (cost: number, { decimals }: Pick<CostFigures, 'decimals'>): string => written(cost, decimals, Math.max(decimals, PRICE_DIGITS));

/** What the customer is asked for one unit: with the decimals of the currency, and four when it is below 1, so that a very small price is not written as nothing. */
export function unitPriceWords(price: number, { decimals }: Pick<CostFigures, 'decimals'>): string {
  const digits = price > 0 && price < 1 ? Math.max(decimals, PRICE_DIGITS) : decimals;
  return written(price, digits, digits);
}

/** What was entered for a charge: "EUR 225.00", "5% of the cost". */
export const chargeValueWords = (charge: Pick<CostCharge, 'basis' | 'value' | 'currency' | 'decimals'>): string =>
  charge.basis === 'percentage' ? `${percentWords(charge.value)} of the cost` : `${charge.currency ?? ''} ${written(charge.value, charge.decimals, charge.decimals)}`.trim();

/** What a charge is for: "Shipping", or "Shipping, sea freight" when it was described. */
export const chargeName = (charge: Pick<CostCharge, 'chargeTypeName' | 'description'>): string => [charge.chargeTypeName, charge.description].filter(Boolean).join(', ');

// --- numbers as they are typed ------------------------------------------------------------------------------------------------------------

const PLAIN_AMOUNT = /^\d{1,12}(\.\d{1,3})?$/;
const GROUPED_AMOUNT = /^\d{1,3}(,\d{3}){1,3}(\.\d{1,3})?$/;

/**
 * An amount of money as a person types or pastes it: digits with at most three decimals after a point, with or without a comma for every thousand ("1250.5", "1,250.50"). Null for anything else, a
 * decimal comma included: it is said beside the field and never guessed.
 */
export function parseAmount(text: string): number | null {
  const typed = text.trim();
  return PLAIN_AMOUNT.test(typed) ? Number(typed) : GROUPED_AMOUNT.test(typed) ? Number(typed.replaceAll(',', '')) : null;
}

/** A percentage as a person types it, with or without its sign: from 0 to the most the server takes, with at most three decimals. */
export function parsePercent(text: string): number | null {
  const typed = text.trim().replace(/\s*%$/, '');
  return /^\d{1,4}(\.\d{1,3})?$/.test(typed) && Number(typed) <= MAX_PERCENT ? Number(typed) : null;
}
