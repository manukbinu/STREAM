import type {
  ProposalDetail,
  ProposalFigures,
  ProposalFile,
  ProposalItem,
  ProposalMail,
  ProposalNote,
  ProposalRfqChoice,
  ProposalSummary,
  ProposalVersion,
  ProposalVersionSummary,
  ProposalWording,
} from '../app/features/operations/proposals/proposal-models';
import type { RecordStep } from '../app/features/operations/record-parts/record-chain';
import { costChain } from './cost-sheet';

/**
 * Proposals as the server describes them, with a made-up customer and items. The ordinary one is the example of docs/adr/0071, made of the cost sheet of docs/adr/0070: three items for 2,940.30 US dollars and
 * 5% of VAT. Nothing is worked out here: a figure that depends on what a test is about is given with it.
 */
export const proposalNote = (code: string, message: string): ProposalNote => ({ code, message });

const item = (number: number, wording: Partial<ProposalWording>, rest: Partial<ProposalItem>): ProposalItem => {
  const reads: ProposalWording = { description: `Item ${number}`, specification: null, manufacturer: null, partNumber: null, deliveryDays: null, ...wording };
  return {
    key: `rfq-${100 + number}`,
    number,
    customerLineReference: `${number}0`,
    materialNumber: null,
    quantity: 10,
    unitCode: 'EA',
    isOffered: true,
    unitPrice: null,
    amount: null,
    offered: reads,
    ...reads,
    ...rest,
  };
};

export const gasketOffer = (overrides: Partial<ProposalItem> = {}): ProposalItem =>
  item(
    1,
    { description: 'Spiral gasket', specification: 'DN100 PN16', manufacturer: 'Flexa', partNumber: 'FG-4', deliveryDays: 14 },
    { materialNumber: '700123', unitPrice: 15.73, amount: 157.3, ...overrides },
  );
export const valveOffer = (overrides: Partial<ProposalItem> = {}): ProposalItem => item(2, { description: 'Ball valve 2"' }, { quantity: 2, unitPrice: 1331, amount: 2662, ...overrides });
export const boltOffer = (overrides: Partial<ProposalItem> = {}): ProposalItem => item(3, { description: 'Stud bolt M16' }, { quantity: 50, unitPrice: 2.42, amount: 121, ...overrides });
export const notQuotedOffer = (number: number): ProposalItem => item(number, { description: 'Pressure gauge' }, { isOffered: false });

export function proposalFigures(overrides: Partial<ProposalFigures> = {}): ProposalFigures {
  const items = overrides.items ?? [gasketOffer(), valveOffer(), boltOffer()];
  return {
    currency: 'USD',
    decimals: 2,
    items,
    itemCount: items.length,
    offeredCount: items.filter((one) => one.isOffered).length,
    total: 2940.3,
    vatPercent: 5,
    vatAmount: 147.02,
    totalWithVat: 3087.32,
    day: '2026-12-23',
    validityDays: 30,
    validUntil: '2027-01-22',
    problems: [],
    warnings: [],
    notes: [],
    stamp: 'stamp-1',
    ...overrides,
  };
}

/** While the cost sheet is not approved nobody knows the prices. */
export const unpricedFigures = (): ProposalFigures =>
  proposalFigures({
    items: [gasketOffer({ unitPrice: null, amount: null }), valveOffer({ unitPrice: null, amount: null }), boltOffer({ unitPrice: null, amount: null })],
    total: null,
    vatAmount: null,
    totalWithVat: null,
    problems: [proposalNote('cost_sheet_open', 'The cost sheet is not approved. Its prices come here as soon as it is.')],
    stamp: 'stamp-0',
  });

export const PROPOSAL_NUMBER = 'PRP-26-00001';

/** The version a proposal starts with: a draft that is ready to be sent. */
export function proposalVersion(overrides: Partial<ProposalVersion> = {}): ProposalVersion {
  return {
    number: 0,
    changeNote: null,
    madeByName: 'Ada Lovelace',
    createdAt: '2026-12-22T09:41:00+00:00',
    sending: 'not_sent',
    sentWay: null,
    sentAt: null,
    sentByName: null,
    attempts: 0,
    lastError: null,
    isChangeable: true,
    mailIsChangeable: true,
    canBeSent: true,
    validityDays: 30,
    vatPercent: 5,
    paymentTerms: '30 days from invoice',
    deliveryTerms: 'DDU',
    contactName: 'Mary Example',
    recipient: 'buyer@example.test',
    cc: [],
    subject: `Proposal ${PROPOSAL_NUMBER} for 6000158172`,
    body: 'Dear Mary Example,\n\nPlease find our proposal attached.',
    terms: [
      { title: 'Warranty', body: 'Twelve months.' },
      { title: 'Returns', body: 'Within 14 days.' },
    ],
    words: [],
    figures: proposalFigures(),
    ...overrides,
  };
}

/** One the customer has: nothing of it can be changed, and what stood there by itself is not kept. */
export const sentVersion = (overrides: Partial<ProposalVersion> = {}): ProposalVersion =>
  proposalVersion({
    sending: 'sent',
    sentAt: '2026-12-23T08:15:00+00:00',
    sentByName: 'Ada Lovelace',
    attempts: 1,
    isChangeable: false,
    mailIsChangeable: false,
    canBeSent: false,
    figures: proposalFigures({ items: [gasketOffer({ offered: null }), valveOffer({ offered: null }), boltOffer({ offered: null })], stamp: '' }),
    ...overrides,
  });

/** One whose mail came back: the address can be put right and the mail sent again. */
export const returnedVersion = (overrides: Partial<ProposalVersion> = {}): ProposalVersion =>
  sentVersion({ sending: 'undelivered', mailIsChangeable: true, canBeSent: true, lastError: 'It came back from at least one of the addresses. Check them on the Message tab before you send it again.', ...overrides });

const summaryOf = (version: ProposalVersion): ProposalVersionSummary => ({
  number: version.number,
  changeNote: version.changeNote,
  madeByName: version.madeByName,
  createdAt: version.createdAt,
  sending: version.sending,
  sentWay: version.sentWay,
  sentAt: version.sentAt,
  sentByName: version.sentByName,
  total: version.sentAt === null ? null : version.figures.total,
  currency: 'USD',
  decimals: 2,
});

export const proposalChain = (status = 'draft', costSheet = 'approved'): readonly RecordStep[] => [...costChain(costSheet), { kind: 'proposal', id: 3, number: PROPOSAL_NUMBER, status }];

export function proposalDetail(overrides: Partial<ProposalDetail> = {}): ProposalDetail {
  const status = overrides.status ?? 'draft';
  const shown = overrides.shown ?? (status === 'draft' ? proposalVersion() : sentVersion());
  return {
    id: 3,
    number: PROPOSAL_NUMBER,
    status,
    latestRevision: shown.number,
    rfqId: 7,
    rfqNumber: 'RFQ-26-00001',
    rfqTitle: 'Gaskets, valves and bolts',
    customerId: 2,
    customerCode: 'SED-C001',
    customerName: 'Example Gas Operations',
    customerRfqNumber: '6000158172',
    shown,
    versions: [summaryOf(shown)],
    mails: [],
    files: [],
    sentAt: shown.sentAt,
    repliedAt: null,
    customerOrderNumber: null,
    customerOrderDate: null,
    notAcceptedReason: null,
    reopenReason: null,
    decidedAt: null,
    decidedByName: null,
    canRemoveRevision: false,
    chain: proposalChain(status),
    createdAt: '2026-12-22T09:41:00+00:00',
    createdByName: 'Ada Lovelace',
    branchId: 1,
    branchName: 'Example Branch',
    isDeleted: false,
    version: 51,
    ...overrides,
  };
}

export const sentProposal = (overrides: Partial<ProposalDetail> = {}): ProposalDetail =>
  proposalDetail({ status: 'sent', files: [sentFile(21, 'pdf'), sentFile(22, 'xlsx')], version: 52, ...overrides });

/** The customer asked for something else: a first revision nobody has sent yet, with the original behind it. */
export function revisedProposal(overrides: Partial<ProposalDetail> = {}): ProposalDetail {
  const shown = overrides.shown ?? proposalVersion({ number: 1, changeNote: 'A longer validity.' });
  return proposalDetail({
    shown,
    latestRevision: 1,
    versions: [summaryOf(proposalVersion({ number: 1, changeNote: 'A longer validity.' })), summaryOf(sentVersion())],
    sentAt: '2026-12-23T08:15:00+00:00',
    canRemoveRevision: true,
    version: 60,
    ...overrides,
  });
}

export function proposalFile(id: number, overrides: Partial<ProposalFile> = {}): ProposalFile {
  return { id, fileName: `note-${id}.pdf`, contentType: 'application/pdf', sizeBytes: 2048, kind: 'person', revision: 0, mailId: null, createdAt: '2026-12-23T08:15:00+00:00', canRemove: true, ...overrides };
}

/** The document as the customer got it. */
export const sentFile = (id: number, format: 'pdf' | 'xlsx', revision = 0): ProposalFile =>
  proposalFile(id, {
    fileName: `${PROPOSAL_NUMBER}.${format}`,
    contentType: format === 'pdf' ? 'application/pdf' : 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
    kind: 'document',
    revision,
    canRemove: false,
  });

export function proposalMail(id: number, overrides: Partial<ProposalMail> = {}): ProposalMail {
  return {
    id,
    revision: 0,
    direction: 'received',
    at: '2026-12-24T07:30:00+00:00',
    senderName: 'Mary Example',
    senderAddress: 'buyer@example.test',
    subject: `RE: Proposal ${PROPOSAL_NUMBER}`,
    text: 'Can it be valid for 60 days?',
    textIsCut: false,
    senderIsUnknown: false,
    senderCheckFailed: false,
    notes: [],
    files: [],
    ...overrides,
  };
}

export function proposalSummary(id: number, overrides: Partial<ProposalSummary> = {}): ProposalSummary {
  return {
    id,
    number: `PRP-26-${String(id).padStart(5, '0')}`,
    revision: 0,
    rfqId: 7,
    rfqNumber: 'RFQ-26-00001',
    rfqTitle: 'Gaskets, valves and bolts',
    customerId: 2,
    customerCode: 'SED-C001',
    customerName: 'Example Gas Operations',
    customerRfqNumber: '6000158172',
    status: 'draft',
    sending: 'not_sent',
    total: 2940.3,
    currency: 'USD',
    decimals: 2,
    sentAt: null,
    repliedAt: null,
    createdAt: '2026-12-22T09:41:00+00:00',
    createdByName: 'Ada Lovelace',
    branchId: 1,
    branchName: 'Example Branch',
    isDeleted: false,
    version: 51,
    ...overrides,
  };
}

export const proposalRfq = (id: number, overrides: Partial<ProposalRfqChoice> = {}): ProposalRfqChoice => ({
  id,
  number: 'RFQ-26-00001',
  title: 'Gaskets, valves and bolts',
  customerCode: 'SED-C001',
  customerName: 'Example Gas Operations',
  proposalId: null,
  proposalNumber: null,
  proposalStatus: null,
  ...overrides,
});
