import type { ValidationErrors, ValidatorFn } from '@angular/forms';
import { textOrNull } from '@erp/core/records';
import type { RadioOption, SelectOption } from '@erp/ui';

// What a company answers a customer's bid sheet with, kept with the RFQ (docs/adr/0059): the technical details (the sheet's 3.1 to 3.10), the bidder's ICV (3.11.x) and the
// documents of the principal (3.12.x). The words are the server's: lower case, with underscores.

/** What a person can attach to the technical details and to the bidder ICV: one file for each. */
export type RfqBidDocumentKind =
  | 'technical_bid'
  | 'catalogue'
  | 'taziz_document'
  | 'technical_qualification'
  | 'commercial_qualification'
  | 'power_of_attorney'
  | 'icv_certificate'
  | 'emiratization_report';

/** The two kinds of additional document, one for each of the two tabs: any number, each of a document type of the company's own. */
export type AdditionalDocumentKind = 'technical_additional' | 'icv_additional';

/** A document of the bid as the server keeps it. Its file name is shown: the bidder's own documents are named by whoever attached them. */
export interface RfqBidDocument {
  readonly id: number;
  readonly kind: RfqBidDocumentKind | AdditionalDocumentKind;
  readonly fileName: string;
  readonly contentType: string;
  readonly size: number;
}

/**
 * An additional document of the technical details or of the bidder ICV, as the server keeps it: one of any number, of a document type of the company's own, and told of by the name it was
 * uploaded with, as the entries of the sheet are. The list of both tabs is one list, in the order the documents were put in; each tab shows its own.
 */
export interface RfqBidAdditionalDocument {
  readonly id: number;
  readonly kind: AdditionalDocumentKind;
  readonly documentTypeId: number;
  readonly documentType: string;
  readonly fileName: string;
  readonly contentType: string;
  readonly size: number;
}

export type BiddingAs = 'agent' | 'direct';
export type IcvType = 'service_provider' | 'goods_manufacturer';
/** The three answers of 3.11.7 and 3.11.8. */
export type YesPartialNo = 'yes' | 'partial' | 'no';
export type PrincipalStructure = 'not_applicable' | 'consortium' | 'joint_venture';

/** The technical details and the bidder ICV of an RFQ, with the documents attached to them. `version` is 0 until the first save. */
export interface RfqBid {
  readonly version: number;
  /** False only for an RFQ that is deleted. */
  readonly isChangeable: boolean;
  /** 3.1 */
  readonly biddingAs: BiddingAs | null;
  /** 3.2 */
  readonly specialInstructions: string | null;
  /** 3.5 */
  readonly hasTechnicalDeviation: boolean | null;
  /** 3.6: whole days, 1 to 999. */
  readonly bidValidityDays: number | null;
  /** 3.11.1 */
  readonly bidderIcvType: IcvType | null;
  /** 3.11.2: 0 to 100, at most two decimals. */
  readonly bidderIcvScore: number | null;
  /** 3.11.4: `yyyy-MM-dd`. */
  readonly icvCertificateExpiry: string | null;
  /** 3.11.6 */
  readonly isLocalManufacturer: boolean | null;
  /** 3.11.7 */
  readonly prequalification: YesPartialNo | null;
  /** 3.11.8 */
  readonly localSourcing: YesPartialNo | null;
  readonly documents: readonly RfqBidDocument[];
  /** The additional documents of both tabs, in the order they were put in. */
  readonly additionalDocuments: readonly RfqBidAdditionalDocument[];
}

/** What is sent to save it: the ten answers (a null one clears it), the version they were read at, and the documents wanted (null leaves them as they are), the fixed ones and the additional ones. */
export interface RfqBidInput {
  readonly version: number;
  readonly biddingAs: BiddingAs | null;
  readonly specialInstructions: string | null;
  readonly hasTechnicalDeviation: boolean | null;
  readonly bidValidityDays: number | null;
  readonly bidderIcvType: IcvType | null;
  readonly bidderIcvScore: number | null;
  readonly icvCertificateExpiry: string | null;
  readonly isLocalManufacturer: boolean | null;
  readonly prequalification: YesPartialNo | null;
  readonly localSourcing: YesPartialNo | null;
  readonly documentIds: readonly number[] | null;
  /** The whole list of both tabs, in order, each with its document type; null leaves them as they are. */
  readonly additionalDocuments: readonly { readonly id: number; readonly documentTypeId: number }[] | null;
}

/**
 * A document of the principal, by what it is and never by what the file was called: that name usually names the supplier, and no RFQ answer may. The document is its own file, so
 * its id is the file's.
 */
export interface RfqPrincipalDocument {
  readonly id: number;
  readonly documentTypeId: number;
  readonly documentType: string;
  readonly contentType: string;
  readonly size: number;
}

/** The principal's ICV (3.12.4) and its documents (3.12.1 to 3.12.3), in the order they are listed. Only a person with the right to see them is sent it. */
export interface RfqPrincipal {
  readonly version: number;
  /** 3.12.4.1 */
  readonly icvType: IcvType | null;
  /** 3.12.4.2 */
  readonly structure: PrincipalStructure | null;
  /** 3.12.4.3 */
  readonly icvScore: number | null;
  readonly documents: readonly RfqPrincipalDocument[];
}

export interface RfqPrincipalInput {
  readonly version: number;
  readonly icvType: IcvType | null;
  readonly structure: PrincipalStructure | null;
  readonly icvScore: number | null;
  /** The whole list, in order; null leaves the documents as they are. */
  readonly documents: readonly { readonly id: number; readonly documentTypeId: number }[] | null;
}

/** What is shown of a bid that has not been saved, and what the window starts with for an RFQ that is not saved yet. */
export const EMPTY_BID: RfqBid = {
  version: 0,
  isChangeable: true,
  biddingAs: null,
  specialInstructions: null,
  hasTechnicalDeviation: null,
  bidValidityDays: null,
  bidderIcvType: null,
  bidderIcvScore: null,
  icvCertificateExpiry: null,
  isLocalManufacturer: null,
  prequalification: null,
  localSourcing: null,
  documents: [],
  additionalDocuments: [],
};

export const EMPTY_PRINCIPAL: RfqPrincipal = { version: 0, icvType: null, structure: null, icvScore: null, documents: [] };

// --- the entries of the sheet that take a file ------------------------------------------------------------------------------------------

/** One entry of the sheet that takes a file: its name, and what kind of document it is. The sheet's own number for it is in a comment beside it, and is not shown. */
export interface BidEntry {
  readonly kind: RfqBidDocumentKind;
  readonly label: string;
}

/** The entries of the technical details that take a file, in the order of the sheet. */
export const TECHNICAL_ENTRIES: readonly BidEntry[] = [
  { kind: 'technical_bid', label: 'Technical bid details' }, // 3.3
  { kind: 'catalogue', label: 'Catalogue, drawing or datasheet' }, // 3.4
  { kind: 'taziz_document', label: 'Taziz invested supporting document' }, // 3.7
  { kind: 'technical_qualification', label: 'Technical qualification statement' }, // 3.8
  { kind: 'commercial_qualification', label: 'Commercial qualification statement' }, // 3.9
  { kind: 'power_of_attorney', label: 'Power of attorney' }, // 3.10
];

/** The entries of the bidder ICV that take a file. */
export const ICV_ENTRIES: readonly BidEntry[] = [
  { kind: 'icv_certificate', label: 'ICV certificate' }, // 3.11.3
  { kind: 'emiratization_report', label: 'Emiratization report, from MOHRE' }, // 3.11.5
];

/** What the file box of the bid takes: a PDF, a picture, a Word, Excel or PowerPoint file, or a .zip of them. The server reads the bytes and has the last word. */
export const BID_FILE_ACCEPT = '.pdf,.png,.jpg,.jpeg,.webp,.doc,.docx,.xls,.xlsx,.ppt,.pptx,.zip';

export const BID_FILE_HINT = 'A PDF, a picture, a Word, Excel or PowerPoint file, or a .zip of them. At most 10 MB.';

// --- the choices ------------------------------------------------------------------------------------------------------------------------

export const BIDDING_AS_OPTIONS: readonly SelectOption<BiddingAs>[] = [
  { value: 'agent', label: 'Agent' },
  { value: 'direct', label: 'Direct' },
];

export const YES_NO_OPTIONS: readonly SelectOption<boolean>[] = [
  { value: true, label: 'Yes' },
  { value: false, label: 'No' },
];

export const ICV_TYPE_OPTIONS: readonly SelectOption<IcvType>[] = [
  { value: 'service_provider', label: 'Service Provider' },
  { value: 'goods_manufacturer', label: 'Goods Manufacturer' },
];

export const STRUCTURE_OPTIONS: readonly SelectOption<PrincipalStructure>[] = [
  { value: 'not_applicable', label: 'Not Applicable' },
  { value: 'consortium', label: 'Consortium' },
  { value: 'joint_venture', label: 'Joint Venture' },
];

const NOT_ANSWERED = 'Not answered';

/** 3.11.6: long sentences, so a list of radio buttons and not a select, which would cut them. "Not answered" is how it is cleared. */
export const LOCAL_MANUFACTURER_OPTIONS: readonly RadioOption<boolean | null>[] = [
  { value: null, label: NOT_ANSWERED },
  { value: true, label: 'Yes, bidding as a local manufacturer (include Industrial License)' },
  { value: false, label: 'Not bidding as a local manufacturer' },
];

/** 3.11.7 */
export const PREQUALIFICATION_OPTIONS: readonly RadioOption<YesPartialNo | null>[] = [
  { value: null, label: NOT_ANSWERED },
  { value: 'yes', label: 'Yes, prequalified for all quoted items and their product groups' },
  { value: 'partial', label: 'Partially prequalified for the product group of the quoted items (please specify in an attachment which ones)' },
  { value: 'no', label: 'Not qualified for any of the product groups of the quoted items' },
];

/** 3.11.8 */
export const LOCAL_SOURCING_OPTIONS: readonly RadioOption<YesPartialNo | null>[] = [
  { value: null, label: NOT_ANSWERED },
  { value: 'yes', label: 'Yes, confirm that products will be sourced from the UAE and that above 50% of the total cost is sourced from the UAE' },
  {
    value: 'partial',
    label: 'Partially yes, confirm that products will be sourced from the UAE and that above 50% of the total cost is sourced from the UAE (attach a list clarifying which items)',
  },
  { value: 'no', label: 'Not confirmed' },
];

// --- what the form holds ----------------------------------------------------------------------------------------------------------------

/** The bid as its form holds it: the two numbers as typed (so that half a number can be told), the rest as the server says them. */
export interface BidFormValue {
  readonly biddingAs: BiddingAs | null;
  readonly specialInstructions: string;
  readonly hasTechnicalDeviation: boolean | null;
  readonly bidValidityDays: string;
  readonly bidderIcvType: IcvType | null;
  readonly bidderIcvScore: string;
  readonly icvCertificateExpiry: string | null;
  readonly isLocalManufacturer: boolean | null;
  readonly prequalification: YesPartialNo | null;
  readonly localSourcing: YesPartialNo | null;
  readonly documents: readonly RfqBidDocument[];
  readonly additionalDocuments: readonly RfqBidAdditionalDocument[];
}

export interface PrincipalFormValue {
  readonly icvType: IcvType | null;
  readonly structure: PrincipalStructure | null;
  readonly icvScore: string;
  readonly documents: readonly RfqPrincipalDocument[];
}

const typed = (number: number | null): string => (number === null ? '' : String(number));

/** What the form holds for a bid the server sent. */
export function bidFormValueOf(bid: RfqBid): BidFormValue {
  return {
    biddingAs: bid.biddingAs,
    specialInstructions: bid.specialInstructions ?? '',
    hasTechnicalDeviation: bid.hasTechnicalDeviation,
    bidValidityDays: typed(bid.bidValidityDays),
    bidderIcvType: bid.bidderIcvType,
    bidderIcvScore: typed(bid.bidderIcvScore),
    icvCertificateExpiry: bid.icvCertificateExpiry,
    isLocalManufacturer: bid.isLocalManufacturer,
    prequalification: bid.prequalification,
    localSourcing: bid.localSourcing,
    documents: bid.documents ?? [],
    additionalDocuments: bid.additionalDocuments ?? [],
  };
}

export function principalFormValueOf(principal: RfqPrincipal): PrincipalFormValue {
  return { icvType: principal.icvType, structure: principal.structure, icvScore: typed(principal.icvScore), documents: principal.documents ?? [] };
}

/** A whole number as typed, or null for nothing; what is not a number is for the validator to refuse before this is asked. */
export function wholeNumberOf(text: string): number | null {
  const trimmed = text.trim();
  return trimmed === '' ? null : Number(trimmed);
}

/** A percentage as typed, kept to two decimals, or null for nothing. */
export function percentOf(text: string): number | null {
  const trimmed = text.trim();
  return trimmed === '' ? null : Math.round(Number(trimmed) * 100) / 100;
}

/** What is sent to save the bid: all ten answers, and the documents the form holds, which are the whole lists. */
export function bidInputOf(value: BidFormValue, version: number): RfqBidInput {
  return {
    version,
    biddingAs: value.biddingAs,
    specialInstructions: textOrNull(value.specialInstructions),
    hasTechnicalDeviation: value.hasTechnicalDeviation,
    bidValidityDays: wholeNumberOf(value.bidValidityDays),
    bidderIcvType: value.bidderIcvType,
    bidderIcvScore: percentOf(value.bidderIcvScore),
    icvCertificateExpiry: value.icvCertificateExpiry,
    isLocalManufacturer: value.isLocalManufacturer,
    prequalification: value.prequalification,
    localSourcing: value.localSourcing,
    documentIds: value.documents.map((document) => document.id),
    additionalDocuments: value.additionalDocuments.map(({ id, documentTypeId }) => ({ id, documentTypeId })),
  };
}

export function principalInputOf(value: PrincipalFormValue, version: number): RfqPrincipalInput {
  return {
    version,
    icvType: value.icvType,
    structure: value.structure,
    icvScore: percentOf(value.icvScore),
    documents: value.documents.map(({ id, documentTypeId }) => ({ id, documentTypeId })),
  };
}

// --- what is typed, judged ------------------------------------------------------------------------------------------------------------

const WHOLE_DAYS = /^\d{1,3}$/;
const PERCENT = /^\d{1,3}(\.\d{1,2})?$/;

/** 3.6: whole days, 1 to 999, or nothing. */
export const validDays: ValidatorFn = (control): ValidationErrors | null => {
  const text = typeof control.value === 'string' ? control.value.trim() : '';
  return text === '' || (WHOLE_DAYS.test(text) && Number(text) >= 1) ? null : { bidDays: true };
};

/** 3.11.2 and 3.12.4.3: 0 to 100 with at most two decimals, or nothing. */
export const validPercent: ValidatorFn = (control): ValidationErrors | null => {
  const text = typeof control.value === 'string' ? control.value.trim() : '';
  return text === '' || (PERCENT.test(text) && Number(text) <= 100) ? null : { percent: true };
};

export const BID_VALIDATION_MESSAGES = {
  bidDays: () => 'Enter a whole number of days, from 1 to 999.',
  percent: () => 'Enter a percentage from 0 to 100, with at most two decimals.',
} as const;

/** What is said of a document that was attached: what kind of file it is, and how large. */
export function fileKindOf(contentType: string): string {
  if (contentType === 'application/pdf') {
    return 'PDF';
  }
  if (/^image\//i.test(contentType)) {
    return 'Picture';
  }
  if (/zip/i.test(contentType)) {
    return 'Zip';
  }
  if (/excel|spreadsheetml/i.test(contentType)) {
    return 'Excel';
  }
  if (/word|wordprocessingml/i.test(contentType)) {
    return 'Word';
  }
  if (/powerpoint|presentationml/i.test(contentType)) {
    return 'PowerPoint';
  }
  return 'File';
}
