import { formatDate, type StatusTone } from '@erp/ui';
import { totalWords } from '../price-comparisons/comparison-models';
import type { RecordStep } from '../record-parts/record-chain';
import { moment, versionName } from '../supplier-quotations/quotation-models';

/**
 * What the customer is offered for an RFQ, as `/api/v1/operations/proposals` describes it (docs/adr/0071). Whoever works with proposals may not have the right to see costs, so nothing here says who sells an
 * item, what it costs or what is earned on it: only what the customer reads. Every figure is worked out by the server, also while a person is still trying things out: the screens show what they are told.
 */

export type ProposalStatus = 'draft' | 'sent' | 'finalised' | 'not_accepted';

/** Where a version stands on its way to the customer. `sending`: nobody knows yet whether the mail left. `another_way`: a person sent it, and said how. */
export type ProposalSending = 'not_sent' | 'sending' | 'sent' | 'failed' | 'undelivered' | 'another_way';

/** The parts of an item that people can put in words of their own. */
export type ProposalField = 'description' | 'specification' | 'manufacturer' | 'part_number' | 'delivery_days';

/** Where a file is from: a mail of the customer, a person, the proposal itself as it was sent, or the customer's order. */
export type ProposalFileKind = 'mail' | 'person' | 'document' | 'order';

/** One proposal in the list. The total of one that is being prepared is what the approved cost sheet says; that of one that was sent is what the customer was told. */
export interface ProposalSummary {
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
  readonly customerRfqNumber: string | null;
  readonly status: ProposalStatus;
  /** Of the latest version. */
  readonly sending: ProposalSending;
  /** What the items come to, without VAT; null while the cost sheet is not approved. */
  readonly total: number | null;
  readonly currency: string | null;
  readonly decimals: number;
  readonly sentAt: string | null;
  readonly repliedAt: string | null;
  readonly createdAt: string;
  readonly createdByName: string;
  readonly branchId: number;
  readonly branchName: string;
  readonly isDeleted: boolean;
  readonly version: number;
}

/** Something a person is told: words of the server that they can act on. */
export interface ProposalNote {
  readonly code: string;
  readonly message: string;
}

/** How an item reads as long as nobody puts it in words of their own. */
export interface ProposalWording {
  readonly description: string;
  readonly specification: string | null;
  readonly manufacturer: string | null;
  readonly partNumber: string | null;
  readonly deliveryDays: number | null;
}

/** One item as the customer reads it. */
export interface ProposalItem extends ProposalWording {
  /** What an answer names it by. It does not change. */
  readonly key: string;
  readonly number: number;
  readonly customerLineReference: string | null;
  readonly materialNumber: string | null;
  readonly quantity: number;
  readonly unitCode: string | null;
  /** The customer reads "Not quoted" for an item without a price. */
  readonly isOffered: boolean;
  /** Null too, like the amount, while the cost sheet is not approved. */
  readonly unitPrice: number | null;
  readonly amount: number | null;
  /** What stands there by itself; null once the version has gone to the customer. */
  readonly offered: ProposalWording | null;
}

/** Everything that is worked out: of what is saved, of what a person is trying out, or of what was sent. */
export interface ProposalFigures {
  readonly currency: string | null;
  readonly decimals: number;
  readonly items: readonly ProposalItem[];
  readonly itemCount: number;
  readonly offeredCount: number;
  /** What the items come to, without VAT; null while the cost sheet is not approved. */
  readonly total: number | null;
  /** Null: there is no VAT line. */
  readonly vatPercent: number | null;
  readonly vatAmount: number | null;
  readonly totalWithVat: number | null;
  /** The day it stands for: the day it was sent, or today. */
  readonly day: string;
  readonly validityDays: number | null;
  /** The last day it is valid. */
  readonly validUntil: string | null;
  /** What has to be put right before it can go to the customer. */
  readonly problems: readonly ProposalNote[];
  /** What somebody has to have read, and said yes to, before it goes. */
  readonly warnings: readonly ProposalNote[];
  /** What is good to know. */
  readonly notes: readonly ProposalNote[];
  /** Another one as soon as the cost sheet says anything else: it goes back when the proposal is sent, so that nobody sends prices they have not seen. Empty once it was sent. */
  readonly stamp: string;
}

/** One thing a person has put in for one item. A delivery time is a number of days in digits. */
export interface ProposalWords {
  readonly key: string;
  readonly field: ProposalField;
  /** What the customer is to read; null to say nothing. */
  readonly value: string | null;
  /** What stood there when the person changed it: the words are used only as long as that is still so. */
  readonly instead: string | null;
}

export interface ProposalTerms {
  readonly title: string;
  readonly body: string;
}

/** One version, for choosing which one to look at. */
export interface ProposalVersionSummary {
  readonly number: number;
  /** What the customer asked for; null for the original. */
  readonly changeNote: string | null;
  readonly madeByName: string;
  readonly createdAt: string;
  readonly sending: ProposalSending;
  readonly sentWay: string | null;
  readonly sentAt: string | null;
  readonly sentByName: string | null;
  /** What the customer was asked in it, without VAT; null for one that has not been sent. */
  readonly total: number | null;
  readonly currency: string | null;
  readonly decimals: number;
}

/** The version the window shows. */
export interface ProposalVersion {
  readonly number: number;
  readonly changeNote: string | null;
  readonly madeByName: string;
  readonly createdAt: string;
  readonly sending: ProposalSending;
  readonly sentWay: string | null;
  readonly sentAt: string | null;
  readonly sentByName: string | null;
  readonly attempts: number;
  /** Why the last attempt to send it failed, or that the mail came back. */
  readonly lastError: string | null;
  /** What the customer reads can be changed: it is the latest version, and has not gone. */
  readonly isChangeable: boolean;
  /** The address and the words of the mail can be changed: also after the mail came back. */
  readonly mailIsChangeable: boolean;
  readonly canBeSent: boolean;
  readonly validityDays: number | null;
  readonly vatPercent: number | null;
  readonly paymentTerms: string | null;
  readonly deliveryTerms: string | null;
  readonly contactName: string | null;
  readonly recipient: string | null;
  readonly cc: readonly string[];
  readonly subject: string | null;
  readonly body: string | null;
  readonly terms: readonly ProposalTerms[];
  readonly words: readonly ProposalWords[];
  readonly figures: ProposalFigures;
}

export interface ProposalFile {
  readonly id: number;
  readonly fileName: string;
  readonly contentType: string;
  readonly sizeBytes: number;
  readonly kind: ProposalFileKind;
  /** The number of the version it belongs to; null for one that has only been uploaded. */
  readonly revision: number | null;
  readonly mailId: number | null;
  readonly createdAt: string;
  /** A person put it in, and the proposal has not ended. */
  readonly canRemove: boolean;
}

/** One mail of a proposal. The address it is from is shown here and nowhere else. */
export interface ProposalMail {
  readonly id: number;
  readonly revision: number;
  readonly direction: 'received' | 'sent';
  readonly at: string;
  readonly senderName: string | null;
  readonly senderAddress: string | null;
  readonly subject: string;
  readonly text: string;
  readonly textIsCut: boolean;
  /** It came from an address that is not on record for the customer. */
  readonly senderIsUnknown: boolean;
  /** The mail service could not confirm who sent it. */
  readonly senderCheckFailed: boolean;
  readonly notes: readonly ProposalNote[];
  readonly files: readonly ProposalFile[];
}

export interface ProposalDetail {
  readonly id: number;
  readonly number: string;
  readonly status: ProposalStatus;
  readonly latestRevision: number;
  readonly rfqId: number;
  readonly rfqNumber: string;
  readonly rfqTitle: string | null;
  readonly customerId: number;
  readonly customerCode: string;
  readonly customerName: string;
  readonly customerRfqNumber: string | null;
  /** The version that was asked for, or the latest. */
  readonly shown: ProposalVersion;
  /** All of them, the latest first. */
  readonly versions: readonly ProposalVersionSummary[];
  /** The oldest first. */
  readonly mails: readonly ProposalMail[];
  readonly files: readonly ProposalFile[];
  readonly sentAt: string | null;
  readonly repliedAt: string | null;
  /** The customer's order, as it was given when the proposal was finalised. */
  readonly customerOrderNumber: string | null;
  readonly customerOrderDate: string | null;
  readonly notAcceptedReason: string | null;
  readonly reopenReason: string | null;
  /** When it was last finalised, not accepted or reopened, and by whom. */
  readonly decidedAt: string | null;
  readonly decidedByName: string | null;
  /** The latest version is a revision that has not gone to the customer, and so can be taken away. */
  readonly canRemoveRevision: boolean;
  /** The RFQ and what was made from it, this one with them, as far as the person may see them. */
  readonly chain: readonly RecordStep[];
  readonly createdAt: string;
  readonly createdByName: string;
  readonly branchId: number;
  readonly branchName: string;
  readonly isDeleted: boolean;
  readonly version: number;
}

/** An RFQ a proposal can be made for, or the one it already has: an RFQ has one. */
export interface ProposalRfqChoice {
  readonly id: number;
  readonly number: string;
  readonly title: string | null;
  readonly customerCode: string;
  readonly customerName: string;
  readonly proposalId: number | null;
  readonly proposalNumber: string | null;
  readonly proposalStatus: ProposalStatus | null;
}

// --- what a person puts in ------------------------------------------------------------------------------------------------------------

export interface AddProposalInput {
  readonly rfqId: number;
}

/** The same for all of them: to see what comes of it, to have the document made of it, to save it, and to send the proposal with it. A field that is empty is empty. */
export interface ProposalInput {
  readonly validityDays: number | null;
  readonly vatPercent: number | null;
  readonly paymentTerms: string | null;
  readonly deliveryTerms: string | null;
  readonly contactName: string | null;
  readonly recipient: string | null;
  readonly cc: readonly string[];
  readonly subject: string | null;
  readonly body: string | null;
  /** The wording of single items: the whole list. Null: it stays as it is saved. */
  readonly words: readonly ProposalWords[] | null;
  /** The terms and conditions, in their order: the whole list. Null: they stay as they are saved. */
  readonly terms: readonly ProposalTerms[] | null;
}

export interface SaveProposalInput extends ProposalInput {
  readonly version: number;
}

export interface SendProposalInput extends SaveProposalInput {
  /** Of the figures the person was looking at. */
  readonly stamp: string;
  /** The person has read the warnings and wants it sent all the same. */
  readonly acknowledgeWarnings: boolean;
}

export interface MarkProposalSentInput extends SendProposalInput {
  /** How it was sent: "SAP Ariba". */
  readonly way: string;
}

export interface FinaliseProposalInput {
  readonly version: number;
  readonly customerOrderNumber: string | null;
  readonly customerOrderDate: string | null;
  /** The customer's order as a file, by the id its upload gave. */
  readonly fileId: number | null;
}

// --- the limits the server holds it to -------------------------------------------------------------------------------------------------

export const MAX_VALIDITY_DAYS = 999;
export const MAX_VAT_PERCENT = 100;
export const MAX_PROPOSAL_DELIVERY_DAYS = 3650;
export const MAX_TERMS_LINE = 500;
export const MAX_CONTACT_NAME = 200;
export const MAX_PROPOSAL_SUBJECT = 300;
export const MAX_PROPOSAL_BODY = 10_000;
/** A mail goes to at most ten addresses: the customer's and nine copies. */
export const MAX_COPIES = 9;
export const MAX_ITEM_DESCRIPTION = 300;
export const MAX_ITEM_SPECIFICATION = 4000;
export const MAX_ITEM_MAKE = 200;
export const MAX_ITEM_PART_NUMBER = 100;
export const MAX_PROPOSAL_TERMS = 50;
export const MAX_TERMS_TITLE = 200;
export const MAX_TERMS_BODY = 10_000;
export const MAX_SENT_WAY = 100;
export const MAX_CHANGE_NOTE = 2000;
export const MAX_PROPOSAL_REASON = 500;
export const MAX_ORDER_NUMBER = 100;
/** The files a person can put in with one version. */
export const MAX_PROPOSAL_FILES = 20;

// --- how it is said --------------------------------------------------------------------------------------------------------------------

interface Said {
  readonly label: string;
  readonly tone: StatusTone;
}

export const PROPOSAL_STATUSES: Readonly<Record<ProposalStatus, Said>> = {
  draft: { label: 'Draft', tone: 'neutral' },
  sent: { label: 'Sent', tone: 'info' },
  finalised: { label: 'Finalised', tone: 'success' },
  not_accepted: { label: 'Not accepted', tone: 'danger' },
};

/** What a badge says of where a proposal stands: in words and a tone, never colour alone. */
export function proposalStatus(proposal: { readonly status: ProposalStatus; readonly isDeleted: boolean }): Said {
  return proposal.isDeleted ? { label: 'Deleted', tone: 'neutral' } : (PROPOSAL_STATUSES[proposal.status] ?? { label: proposal.status, tone: 'neutral' });
}

const SENDINGS: Readonly<Record<ProposalSending, Said>> = {
  not_sent: { label: 'Not sent yet', tone: 'neutral' },
  sending: { label: 'On its way', tone: 'info' },
  sent: { label: 'Sent', tone: 'success' },
  failed: { label: 'Not sent: it failed', tone: 'danger' },
  undelivered: { label: 'Could not be delivered', tone: 'danger' },
  another_way: { label: 'Sent another way', tone: 'success' },
};

/** Where a version stands on its way to the customer. */
export const versionOnItsWay = (version: { readonly sending: ProposalSending }): Said => SENDINGS[version.sending];

/** What a row of the list says about the ones somebody has to look after: the mail did not arrive, or nobody knows whether it left. Nothing for the others. */
export const sendingTrouble = ({ sending }: Pick<ProposalSummary, 'sending'>): string | null =>
  sending === 'failed' || sending === 'undelivered' || sending === 'sending' ? SENDINGS[sending].label : null;

const by = (name: string | null): string => (name === null ? '' : ` by ${name}`);

/** Where a version stands, in a sentence. */
export function versionStanding(version: ProposalVersion): string {
  const sent = version.sentAt === null ? '' : ` on ${moment(version.sentAt)}`;
  switch (version.sending) {
    case 'sent':
      return `Sent${sent}${by(version.sentByName)}.`;
    case 'another_way':
      return `Sent${version.sentWay === null ? ' another way' : ` through ${version.sentWay}`}, as ${version.sentByName ?? 'somebody'} said${sent}.`;
    case 'sending':
      return 'It was given to the mail service, which has not said whether it went. Send it again to find out: one that has gone does not go twice.';
    case 'undelivered':
      return `Sent${sent}${by(version.sentByName)}, and it came back.`;
    case 'failed':
      return `It could not be sent${version.attempts > 1 ? ` (tried ${version.attempts} times)` : ''}.`;
    default:
      return `Made on ${moment(version.createdAt)}${by(version.madeByName)}. It has not been sent to the customer yet.`;
  }
}

/** What a version is chosen by: where it stands, and what it came to. */
export function versionDescription(version: ProposalVersionSummary): string {
  const { label } = versionOnItsWay(version);
  return version.total === null ? label : `${label}, ${totalWords(version.total, version)}`;
}

const WORDING: readonly (keyof ProposalWording)[] = ['description', 'specification', 'manufacturer', 'partNumber', 'deliveryDays'];

/** Whether an item reads the same either way. */
export const saysTheSame = (one: ProposalWording, other: ProposalWording): boolean => WORDING.every((name) => one[name] === other[name]);

/** Somebody put the item in words of their own: it says something else than what stands there by itself. */
export const isReworded = (item: ProposalItem): boolean => item.offered !== null && !saysTheSame(item, item.offered);

/** "30 days, until 22 Jan 2027". */
export function validityWords({ validityDays, validUntil }: Pick<ProposalFigures, 'validityDays' | 'validUntil'>): string | null {
  if (validityDays === null) {
    return null;
  }
  const days = validityDays === 1 ? '1 day' : `${validityDays} days`;
  return validUntil === null ? days : `${days}, until ${formatDate(validUntil)}`;
}

/** "Revision 2 of PRP-26-00001", or the number alone for the original. */
export const proposalVersionName = (number: string, revision: number): string => (revision === 0 ? number : `${versionName(revision)} of ${number}`);

// --- numbers and addresses as they are typed ---------------------------------------------------------------------------------------------

const wholeNumber = (text: string, least: number, most: number): number | null => {
  const typed = text.trim();
  return /^\d{1,4}$/.test(typed) && Number(typed) >= least && Number(typed) <= most ? Number(typed) : null;
};

/** For how many days a proposal is valid; null for anything that is not a number of days the server takes. */
export const parseValidity = (text: string): number | null => wholeNumber(text, 1, MAX_VALIDITY_DAYS);

/** In how many days an item is delivered: 0 is from stock. */
export const parseDeliveryDays = (text: string): number | null => wholeNumber(text, 0, MAX_PROPOSAL_DELIVERY_DAYS);

/** A VAT percentage as a person types it, with or without its sign: from 0 to 100, with at most three decimals. */
export function parseVat(text: string): number | null {
  const typed = text.trim().replace(/\s*%$/, '');
  return /^\d{1,3}(\.\d{1,3})?$/.test(typed) && Number(typed) <= MAX_VAT_PERCENT ? Number(typed) : null;
}

/** The addresses in a field, as a mail program takes them: after a comma, a semicolon or on a line of their own, each once. */
export function addressesOf(text: string): readonly string[] {
  const addresses = new Map<string, string>();
  for (const typed of text.split(/[,;\s]+/)) {
    if (typed !== '' && !addresses.has(typed.toLowerCase())) {
      addresses.set(typed.toLowerCase(), typed);
    }
  }
  return [...addresses.values()];
}
