import type { StatusTone } from '@erp/ui';
import { supplierLabel } from '../record-parts/supplier-name';
import type { QuotationStatus } from '../supplier-quotations/quotation-models';

/**
 * What the Suppliers tab of an RFQ holds, as `GET /api/v1/operations/rfqs/{id}/enquiries` describes it. A supplier is known by its code (its ID) and its name
 * (docs/adr/0068) and by nothing else: no answer carries a supplier's email address, telephone number or contacts, and nothing here asks for one.
 */

/** Where one supplier's enquiry stands: offered and not saved, saved, on its way, gone, tried and not gone, or gone and come back because it could not be delivered. */
export type EnquiryStatus = 'not_planned' | 'not_sent' | 'sending' | 'sent' | 'failed' | 'undelivered';

/**
 * How the supplier came to be offered for a line (docs/adr/0075): named on the item, one that deals in the manufacturer (`manufacturer`), the manufacturer itself, asked directly
 * (`manufacturer_self`: a manufacturer is a supplier of the Manufacturer category, and it is asked once it has an email address), or named in the customer's document (`document`). `several` is
 * never said of one supplier.
 */
export type EnquiryBasis = 'item' | 'manufacturer' | 'manufacturer_self' | 'document' | 'several';

/** Why nobody can be asked about a line. */
export type UncoveredReason = 'no_item' | 'no_supplier';

export interface EnquiryLinePlan {
  readonly rfqLineId: number;
  readonly lineNumber: number;
  readonly itemCode: string | null;
  readonly description: string;
  readonly quantity: number;
  readonly unitCode: string | null;
  /** Whether this supplier is asked about the line. A line it supplies is asked by default; a person can leave it out. */
  readonly included: boolean;
  /** Null when the supplier is only there because it was saved. */
  readonly basis: EnquiryBasis | null;
  /** The codes of the certificates the line asks the supplier for. */
  readonly certificateCodes: readonly string[];
}

/** A remark about what would be sent: `customer_named` says the customer is named in the words (or a line) that go to the supplier. */
export interface EnquiryWarning {
  readonly code: string;
  /** Which words: "The subject", "The message", "Line 3, description". */
  readonly where: string;
  readonly message: string;
}

/** What the supplier answered to the RFQ, as its card names it: the quotation, its latest version (0 is the original) and where it stands. The prices are behind the quotation's own right. */
export interface EnquiryQuotation {
  readonly id: number;
  readonly number: string;
  readonly latestRevision: number;
  readonly status: QuotationStatus;
}

/** The mailbox enquiries leave from, the company's own, and whether anything can be sent from it now (docs/adr/0066). */
export interface EnquirySender {
  readonly address: string | null;
  readonly name: string | null;
  readonly canSend: boolean;
  /** Why not, in words to act on. */
  readonly problem: string | null;
}

export interface EnquirySupplierPlan {
  readonly supplierId: number;
  readonly supplierCode: string;
  readonly supplierName: string;
  /** Null until the enquiry has been saved. */
  readonly enquiryId: number | null;
  readonly status: EnquiryStatus;
  readonly canBeSent: boolean;
  readonly cannotBeSentBecause: string | null;
  readonly sentAt: string | null;
  readonly sentByName: string | null;
  readonly attempts: number;
  readonly lastError: string | null;
  /** What this supplier is told: its own words if it has any, else the RFQ's. */
  readonly subject: string;
  readonly body: string;
  readonly hasOwnText: boolean;
  readonly hasSheet: boolean;
  readonly lines: readonly EnquiryLinePlan[];
  readonly warnings: readonly EnquiryWarning[];
  /** Null until the supplier has a quotation for the RFQ. */
  readonly quotation: EnquiryQuotation | null;
}

/** How a supplier of the plan is called to a person: "SED-V921 · COMEM S.p.A.". Its code alone is what the tab tells one supplier from another by. */
export const planSupplierLabel = (supplier: Pick<EnquirySupplierPlan, 'supplierCode' | 'supplierName'>): string =>
  supplierLabel({ code: supplier.supplierCode, name: supplier.supplierName });

export interface EnquiryUncoveredLine {
  readonly rfqLineId: number;
  readonly lineNumber: number;
  readonly description: string;
  readonly reason: UncoveredReason;
}

export interface RfqEnquiryPlan {
  readonly rfqStatus: string;
  /** The suppliers can be asked: the RFQ is approved (or already sent to some). Otherwise there is nothing else in the plan. */
  readonly isOpen: boolean;
  /** The person may change the plan and send. */
  readonly canSend: boolean;
  readonly subject: string;
  readonly body: string;
  /** `yyyy-MM-dd`. */
  readonly replyBy: string | null;
  readonly hasSavedText: boolean;
  /** What the company's own words (or the system's) make for this RFQ. */
  readonly defaultSubject: string;
  readonly defaultBody: string;
  readonly suppliers: readonly EnquirySupplierPlan[];
  readonly uncovered: readonly EnquiryUncoveredLine[];
  /** The version of the RFQ the plan was read at. */
  readonly version: number;
}

/** A supplier to be asked, which of the lines it is asked about, and its own words (null: the RFQ's). */
export interface EnquirySupplierInput {
  readonly supplierId: number;
  readonly lineIds: readonly number[];
  readonly subject: string | null;
  readonly body: string | null;
}

/** What the tab saves: the whole of it, as the server wants it (a supplier that is left out is not asked, unless its enquiry has gone). */
export interface SaveEnquiryPlanInput {
  readonly version: number;
  readonly subject: string;
  readonly body: string;
  readonly replyBy: string | null;
  readonly suppliers: readonly EnquirySupplierInput[];
}

// --- how it is said -----------------------------------------------------------------------------------------------------------------

const STATUSES: Readonly<Record<EnquiryStatus, { readonly label: string; readonly tone: StatusTone }>> = {
  not_planned: { label: 'Not saved yet', tone: 'neutral' },
  not_sent: { label: 'Not sent yet', tone: 'info' },
  sending: { label: 'Sending', tone: 'warning' },
  sent: { label: 'Sent', tone: 'success' },
  failed: { label: 'Failed', tone: 'danger' },
  undelivered: { label: 'Could not be delivered', tone: 'danger' },
};

/** What a chip says of where an enquiry stands: in words and a tone, never colour alone. A status that is not known is shown as the server wrote it. */
export function enquiryStatus(status: string): { readonly label: string; readonly tone: StatusTone } {
  return STATUSES[status as EnquiryStatus] ?? { label: `${status.charAt(0).toUpperCase()}${status.slice(1).replaceAll('_', ' ')}`, tone: 'neutral' };
}

/** What a small chip says of how a supplier was found for a line, and what its tooltip adds. */
export const BASIS_LABELS: Readonly<Record<EnquiryBasis, string>> = {
  item: 'Item',
  manufacturer: 'Manufacturer',
  manufacturer_self: 'The manufacturer',
  document: 'Document',
  several: 'Several ways',
};
export const BASIS_EXPLAINED: Readonly<Record<EnquiryBasis, string>> = {
  item: 'Named on the item',
  manufacturer: 'Deals in the manufacturer',
  manufacturer_self: 'The manufacturer itself, asked directly',
  document: "Named in the customer's document",
  several: 'Found in more than one way',
};

/** Why nobody can be asked about a line, in words. */
export function uncoveredWords(reason: string): string {
  switch (reason) {
    case 'no_item':
      return 'No item yet';
    case 'no_supplier':
      return 'No supplier: name one on the item';
    default:
      return reason;
  }
}

/** What the tab says of a quantity: no trailing zeros, with the unit. */
export function quantityWords(quantity: number, unitCode: string | null): string {
  const number = new Intl.NumberFormat('en-GB', { maximumFractionDigits: 4 }).format(quantity);
  return unitCode === null ? number : `${number} ${unitCode}`;
}

// --- what the person decides ------------------------------------------------------------------------------------------------------------

/** What is decided about one supplier. `included` has a flag for each line of the supplier, in the order the plan gives them. */
export interface SupplierDraft {
  readonly supplierId: number;
  readonly included: readonly boolean[];
  /** The supplier has words of its own. */
  readonly own: boolean;
  readonly subject: string;
  readonly body: string;
}

/** What is decided on the tab: the words every supplier is told, the day to reply by, and the suppliers. */
export interface PlanDraft {
  readonly subject: string;
  readonly body: string;
  readonly replyBy: string | null;
  readonly suppliers: readonly SupplierDraft[];
}

/** An enquiry that has gone (also one that came back) or is going cannot be changed by anybody. */
export const isLocked = (supplier: Pick<EnquirySupplierPlan, 'status'>): boolean => supplier.status === 'sent' || supplier.status === 'sending' || supplier.status === 'undelivered';

/** The plan as the person decided it: what the form starts from, and what "unchanged" is. */
export function draftOf(plan: RfqEnquiryPlan): PlanDraft {
  return {
    subject: plan.subject,
    body: plan.body,
    replyBy: plan.replyBy,
    suppliers: plan.suppliers.map((supplier) => ({
      supplierId: supplier.supplierId,
      included: supplier.lines.map((line) => line.included),
      own: supplier.hasOwnText,
      subject: supplier.subject,
      body: supplier.body,
    })),
  };
}

/** Whether two decisions are the same. A supplier's own words only count while it has them: otherwise it says what every supplier says. */
export function sameDraft(a: PlanDraft, b: PlanDraft): boolean {
  return (
    a.subject === b.subject &&
    a.body === b.body &&
    a.replyBy === b.replyBy &&
    a.suppliers.length === b.suppliers.length &&
    a.suppliers.every((supplier, index) => {
      const other = b.suppliers[index];
      return (
        supplier.supplierId === other.supplierId &&
        supplier.own === other.own &&
        (!supplier.own || (supplier.subject === other.subject && supplier.body === other.body)) &&
        supplier.included.length === other.included.length &&
        supplier.included.every((flag, line) => flag === other.included[line])
      );
    })
  );
}

/** The lines a supplier is asked about, as the person decided it. */
export function askedLineIds(supplier: EnquirySupplierPlan, decided: SupplierDraft | undefined): readonly number[] {
  return supplier.lines.filter((line, index) => decided?.included[index] ?? line.included).map((line) => line.rfqLineId);
}

/** How many suppliers are asked about at least one line, as decided (one whose enquiry has gone counts as asked). */
export function suppliersAsked(plan: RfqEnquiryPlan, draft: PlanDraft): number {
  return plan.suppliers.filter((supplier, index) => isLocked(supplier) || askedLineIds(supplier, draft.suppliers[index]).length > 0).length;
}

/**
 * What is sent to save the decision. A supplier that is asked about no line is left out (it is not asked), and so is one whose enquiry has gone or is
 * going (the server keeps it as it is, and refuses anything else). Words that are the supplier's own go as its own; otherwise it says what every supplier
 * says, which is `null`.
 */
export function planInputOf(plan: RfqEnquiryPlan, draft: PlanDraft): SaveEnquiryPlanInput {
  const suppliers: EnquirySupplierInput[] = [];
  plan.suppliers.forEach((supplier, index) => {
    const decided = draft.suppliers[index];
    const lineIds = askedLineIds(supplier, decided);
    if (isLocked(supplier) || lineIds.length === 0) {
      return;
    }

    suppliers.push({
      supplierId: supplier.supplierId,
      lineIds,
      subject: decided?.own ? decided.subject.trim() : null,
      body: decided?.own ? decided.body.trim() : null,
    });
  });

  return { version: plan.version, subject: draft.subject.trim(), body: draft.body.trim(), replyBy: draft.replyBy, suppliers };
}

/** Whether the words hold the RFQ's number, which a supplier's reply is found by, whatever case it is written in. */
export const holdsRfqNumber = (subject: string, number: string): boolean => number !== '' && subject.toLowerCase().includes(number.toLowerCase());

/**
 * Whether an enquiry can go with the rest (as far as the plan says): it has not gone, it can be sent, and it is asked about at least one line. One that came back is left to be sent again
 * on its own, once somebody has looked at the supplier's address: it would only come back again. The words of the supplier that the server judges (the customer named in them) are not part
 * of this: they are what the person is asked to confirm.
 */
export const canSendNow = (supplier: EnquirySupplierPlan, asked: number): boolean => supplier.canBeSent && supplier.status !== 'sent' && supplier.status !== 'undelivered' && asked > 0;
