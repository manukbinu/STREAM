import type { StatusTone } from '@erp/ui';
import type { ExchangeRate, ExchangeRateInput } from '../record-parts/exchange-rates';
import type { RecordStep } from '../record-parts/record-chain';
import type { RecordVersion } from '../record-parts/version-choice';
import { formatQuantity } from '../rfqs/rfq-models';

/**
 * The suppliers' prices for an RFQ side by side, as `/api/v1/operations/price-comparisons` describes them (docs/adr/0069). Every figure is worked out by the server, also while a person is
 * still trying things out: the screens show what they are told and add nothing up. A supplier is shown by its ID and name; no address or number of it is ever here.
 */

/** The last two are how the proposal of the RFQ ended: the comparison is locked with it. */
export type ComparisonStatus = 'draft' | 'completed' | 'finalised' | 'not_accepted';

/** What a person says about an item: nothing of their own (the lowest price is selected), one supplier, that nobody quotes it, or that it is no part of what is offered. */
export type ComparisonChoice = 'lowest' | 'supplier' | 'not_quoted' | 'left_out';

/** What becomes of an item. */
export type ComparisonOutcome = 'offered' | 'not_quoted' | 'left_out';

/** One comparison in the list. The figures of a draft are what the quotations say now; those of a completed one are what was kept. */
export interface ComparisonSummary {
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
  readonly status: ComparisonStatus;
  /** How many items there are, without the ones that are left out. */
  readonly itemCount: number;
  /** For how many of them a supplier is selected. */
  readonly offeredCount: number;
  /** Null while the currency is still to be chosen. */
  readonly selectedTotal: number | null;
  readonly currency: string | null;
  /** How many decimals an amount of the currency is written with. */
  readonly decimals: number;
  readonly createdAt: string;
  readonly createdByName: string;
  readonly completedAt: string | null;
  readonly completedByName: string | null;
  readonly branchId: number;
  readonly branchName: string;
  readonly isDeleted: boolean;
  readonly version: number;
}

/** Something a person is told: words of the server that they can act on. */
export interface ComparisonNote {
  readonly code: string;
  readonly message: string;
  /** It keeps a price from being compared, so that it cannot be selected. */
  readonly blocks: boolean;
}

/** One supplier that has given prices: a column. */
export interface ComparisonSupplier {
  readonly supplierId: number;
  readonly code: string;
  readonly name: string;
  readonly quotationId: number;
  readonly quotationNumber: string;
  /** The version of its quotation whose prices count: 0 for the original. */
  readonly version: number;
  readonly validUntil: string | null;
  /** What it was asked for. That it quotes on other terms is said in its remarks. */
  readonly deliveryTerms: string | null;
  /** What it says about the quotation as a whole. */
  readonly remarks: string | null;
  /** For how many of the items it has a price that can be compared, and what those come to. */
  readonly itemsPriced: number;
  readonly total: number;
  readonly notes: readonly ComparisonNote[];
}

/** A supplier that was asked and has given no price yet. */
export interface ComparisonSilentSupplier {
  readonly supplierId: number;
  readonly code: string;
  readonly name: string;
  readonly quotationId: number | null;
  readonly quotationNumber: string | null;
}

/** What one supplier says about one item: a cell. A supplier without one was not asked for the item; one whose `unitPrice` is null was, and gave no price. */
export interface ComparisonOffer {
  readonly supplierId: number;
  readonly version: number;
  /** The price as the supplier gave it, in `currency`. */
  readonly unitPrice: number | null;
  readonly currency: string | null;
  /** How many decimals an amount of `currency` is written with: two for most, none for the yen. */
  readonly decimals: number;
  readonly rate: number | null;
  /** The same in the currency of the comparison; null when it cannot be compared, and the notes say why. */
  readonly price: number | null;
  /** What the whole quantity costs. */
  readonly amount: number | null;
  readonly deliveryDays: number | null;
  readonly validUntil: string | null;
  readonly countryOfOrigin: string | null;
  readonly offeredManufacturer: string | null;
  readonly offeredPartNumber: string | null;
  readonly remarks: string | null;
  readonly isLowest: boolean;
  readonly canBeSelected: boolean;
  readonly notes: readonly ComparisonNote[];
}

/** One item with everybody's offer for it: a row. */
export interface ComparisonItem {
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
  readonly unitId: number | null;
  readonly unitCode: string | null;
  readonly choice: ComparisonChoice;
  /** The supplier a person chose. */
  readonly chosenSupplierId: number | null;
  readonly reason: string | null;
  /** Whose price is selected when nobody chooses. */
  readonly lowestSupplierId: number | null;
  /** Whose price is selected. */
  readonly selectedSupplierId: number | null;
  /** Null while it is still to be decided. */
  readonly outcome: ComparisonOutcome | null;
  /** A lower price is not selected, so it has to be said why. */
  readonly needsReason: boolean;
  /** The RFQ does not ask for it: a revision of a supplier's quotation does. */
  readonly isAdded: boolean;
  readonly offers: readonly ComparisonOffer[];
}

/** Everything that is worked out: of what is saved, or of what a person is trying out. */
export interface ComparisonFigures {
  /** Null while a person has to choose it. */
  readonly currency: string | null;
  readonly decimals: number;
  /** What the other currencies that are quoted in are worth in it. */
  readonly rates: readonly ExchangeRate[];
  readonly suppliers: readonly ComparisonSupplier[];
  readonly withoutPrices: readonly ComparisonSilentSupplier[];
  readonly items: readonly ComparisonItem[];
  readonly itemCount: number;
  readonly offeredCount: number;
  readonly selectedTotal: number | null;
  /** What has to be put right before the comparison can be completed. */
  readonly problems: readonly ComparisonNote[];
  /** What a person has to have read before it can be completed; of a completed one, what they had read. */
  readonly toConfirm: readonly ComparisonNote[];
  /** Another one as soon as anything the suppliers offer is another: it goes back when the comparison is completed, so that nobody completes one with prices they have not seen. */
  readonly stamp: string;
}

export interface ComparisonDetail {
  readonly id: number;
  readonly number: string;
  /** The number of the version that is shown: the one that was asked for, or the latest. */
  readonly revision: number;
  readonly latestRevision?: number;
  /** All of them, the latest first. */
  readonly versions?: readonly RecordVersion[];
  readonly status: ComparisonStatus;
  readonly rfqId: number;
  readonly rfqNumber: string;
  readonly rfqTitle: string | null;
  readonly customerId: number;
  readonly customerCode: string;
  readonly customerName: string;
  readonly customerRfqNumber: string | null;
  readonly remarks: string | null;
  readonly figures: ComparisonFigures;
  /** The RFQ and what was made from it, this one with them, as far as the person may see them. */
  readonly chain: readonly RecordStep[];
  readonly createdAt: string;
  readonly createdByName: string;
  readonly completedAt: string | null;
  readonly completedByName: string | null;
  readonly branchId: number;
  readonly branchName: string;
  readonly isDeleted: boolean;
  readonly version: number;
}

/** An RFQ whose prices can be compared, or the comparison it already has: an RFQ has one. */
export interface ComparisonRfqChoice {
  readonly id: number;
  readonly number: string;
  readonly title: string | null;
  readonly customerCode: string;
  readonly customerName: string;
  readonly suppliersWithPrices: number;
  readonly comparisonId: number | null;
  readonly comparisonNumber: string | null;
  readonly comparisonStatus: ComparisonStatus | null;
}

// --- what a person puts in ------------------------------------------------------------------------------------------------------------

export interface AddComparisonInput {
  readonly rfqId: number;
}

/** What is said about one item, as a whole. */
export interface ComparisonLineInput {
  readonly key: string;
  readonly quantity: number;
  readonly unitId: number | null;
  readonly choice: ComparisonChoice;
  readonly supplierId: number | null;
  readonly reason: string | null;
}

/** The same for all three: to see what comes of it, to save it, and to complete the comparison with it. An item that is left out stays as it is saved. */
export interface ComparisonInput {
  readonly currency: string | null;
  readonly rates: readonly ExchangeRateInput[];
  readonly remarks: string | null;
  readonly lines: readonly ComparisonLineInput[];
}

export interface SaveComparisonInput extends ComparisonInput {
  readonly version: number;
}

export interface CompleteComparisonInput extends SaveComparisonInput {
  /** Of the figures the person was looking at. */
  readonly stamp: string;
  /** The person has read what was pointed out. */
  readonly acknowledged: boolean;
}

// --- the limits the server holds it to -------------------------------------------------------------------------------------------------

export const MAX_COMPARISON_REMARKS = 2000;
export const MAX_REASON = 500;

// --- how it is said --------------------------------------------------------------------------------------------------------------------

export const COMPARISON_STATUSES: Readonly<Record<ComparisonStatus, { readonly label: string; readonly tone: StatusTone }>> = {
  draft: { label: 'Draft', tone: 'neutral' },
  completed: { label: 'Completed', tone: 'success' },
  finalised: { label: 'Finalised', tone: 'success' },
  not_accepted: { label: 'Not accepted', tone: 'danger' },
};

/** What a badge says of where a comparison stands: in words and a tone, never colour alone. */
export function comparisonStatus(comparison: { readonly status: ComparisonStatus; readonly isDeleted: boolean }): { readonly label: string; readonly tone: StatusTone } {
  return comparison.isDeleted ? { label: 'Deleted', tone: 'neutral' } : (COMPARISON_STATUSES[comparison.status] ?? { label: comparison.status, tone: 'neutral' });
}

const written = (value: number, least: number, most: number): string => new Intl.NumberFormat('en-US', { minimumFractionDigits: least, maximumFractionDigits: most }).format(value);

/** The most decimals a unit price is written with. */
const PRICE_DIGITS = 4;

/** An amount with the decimals its currency has: "2,430.00", and none for the yen. */
export const amountWords = (amount: number, decimals: number): string => written(amount, decimals, decimals);

/** "USD 2,430.00", or the amount alone while no currency is chosen. */
export const totalWords = (amount: number, { currency, decimals }: Pick<ComparisonFigures, 'currency' | 'decimals'>): string =>
  `${currency === null ? '' : `${currency} `}${amountWords(amount, decimals)}`;

/**
 * A unit price in the currency of the comparison, as the printed page writes it. One the supplier gave in that currency has the digits the supplier gave; a converted one has those of the
 * currency, or four when it is below 1, so that a very small price is not written as nothing.
 */
export function priceWords(price: number, offer: Pick<ComparisonOffer, 'currency'>, { currency, decimals }: Pick<ComparisonFigures, 'currency' | 'decimals'>): string {
  const most = Math.max(decimals, PRICE_DIGITS);
  return offer.currency === currency ? written(price, decimals, most) : price > 0 && price < 1 ? written(price, most, most) : amountWords(price, decimals);
}

/** The price as the supplier wrote it, "EUR 12.80": said beside the one that is compared when that is in another currency, and alone when it cannot be compared. Null when there is nothing to add. */
export function ownPriceWords(offer: ComparisonOffer, { currency }: Pick<ComparisonFigures, 'currency'>): string | null {
  if (offer.unitPrice === null || (offer.currency === currency && offer.canBeSelected)) {
    return null;
  }
  return `${offer.currency === null ? '' : `${offer.currency} `}${written(offer.unitPrice, offer.decimals, PRICE_DIGITS)}`;
}

/** The currencies the suppliers quote in, in the order of the alphabet: "AED", "EUR", "USD". */
export const quotedCurrencies = ({ items }: Pick<ComparisonFigures, 'items'>): readonly string[] =>
  [...new Set(items.flatMap((item) => item.offers.flatMap((offer) => (offer.unitPrice === null ? [] : (offer.currency ?? [])))))].sort();

/** "10 EA". */
export const quantityWords = ({ quantity, unitCode }: Pick<ComparisonItem, 'quantity' | 'unitCode'>): string => `${formatQuantity(quantity)}${unitCode === null ? '' : ` ${unitCode}`}`;

/** "8 of 9": how many of the items somebody has a price for. */
export const countWords = (some: number, all: number): string => `${some} of ${all}`;

/** "14 days", "1 day", "From stock". */
export const deliveryWords = (days: number): string => (days === 0 ? 'From stock' : days === 1 ? '1 day' : `${days} days`);

export const offerOf = (item: ComparisonItem, supplierId: number | null): ComparisonOffer | null => item.offers.find((offer) => offer.supplierId === supplierId) ?? null;
