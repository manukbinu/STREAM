import { FormControl } from '@angular/forms';
import {
  BID_VALIDATION_MESSAGES,
  EMPTY_BID,
  EMPTY_PRINCIPAL,
  ICV_ENTRIES,
  LOCAL_MANUFACTURER_OPTIONS,
  LOCAL_SOURCING_OPTIONS,
  PREQUALIFICATION_OPTIONS,
  TECHNICAL_ENTRIES,
  bidFormValueOf,
  bidInputOf,
  fileKindOf,
  percentOf,
  principalFormValueOf,
  principalInputOf,
  validDays,
  validPercent,
  wholeNumberOf,
  type BidFormValue,
  type RfqBid,
} from './rfq-bid-models';

const ANSWERED: RfqBid = {
  version: 3,
  isChangeable: true,
  biddingAs: 'direct',
  specialInstructions: 'Deliver in two lots.',
  hasTechnicalDeviation: false,
  bidValidityDays: 30,
  bidderIcvType: 'service_provider',
  bidderIcvScore: 70.3,
  icvCertificateExpiry: '2027-12-31',
  isLocalManufacturer: false,
  prequalification: 'partial',
  localSourcing: 'no',
  documents: [{ id: 31, kind: 'technical_bid', fileName: 'tech-bid.pdf', contentType: 'application/pdf', size: 3072 }],
  additionalDocuments: [
    { id: 32, kind: 'icv_additional', documentTypeId: 5, documentType: 'Price Breakdown', fileName: 'audit.pdf', contentType: 'application/pdf', size: 51_200 },
  ],
};

const errorsOf = (check: typeof validDays, value: unknown) => check(new FormControl(value));

describe('the answers typed for the bid', () => {
  describe('3.6, the days a bid stays valid', () => {
    it.each(['', '  ', '1', '30', ' 30 ', '999'])('accepts "%s"', (text) => {
      expect(errorsOf(validDays, text)).toBeNull();
    });

    it.each(['0', '00', '1000', '-5', '12.5', '12a', 'abc', '1e2'])('refuses "%s"', (text) => {
      expect(errorsOf(validDays, text)).toEqual({ bidDays: true });
    });
  });

  describe('3.11.2 and 3.12.4.3, a percentage', () => {
    it.each(['', ' ', '0', '5', '70.3', '65.25', '100', '100.00', ' 12.5 '])('accepts "%s"', (text) => {
      expect(errorsOf(validPercent, text)).toBeNull();
    });

    it.each(['100.01', '101', '-1', '5.123', '12,5', 'abc', '1e2', '.5', '5.'])('refuses "%s"', (text) => {
      expect(errorsOf(validPercent, text)).toEqual({ percent: true });
    });
  });

  it('says what is wrong in the words of the sheet', () => {
    expect(BID_VALIDATION_MESSAGES.bidDays()).toBe('Enter a whole number of days, from 1 to 999.');
    expect(BID_VALIDATION_MESSAGES.percent()).toBe('Enter a percentage from 0 to 100, with at most two decimals.');
  });

  it('reads a number as typed, and nothing as nothing', () => {
    expect(wholeNumberOf(' 30 ')).toBe(30);
    expect(wholeNumberOf('')).toBeNull();
    expect(percentOf('70.30')).toBe(70.3);
    // A number that is not exact in binary is sent as it was typed.
    expect(percentOf('0.07')).toBe(0.07);
    expect(percentOf('1.1')).toBe(1.1);
    expect(percentOf('  ')).toBeNull();
  });
});

describe('what the form holds for a bid', () => {
  it('shows the two numbers as typed, and every answer that was not given as nothing', () => {
    expect(bidFormValueOf(ANSWERED)).toEqual({
      biddingAs: 'direct',
      specialInstructions: 'Deliver in two lots.',
      hasTechnicalDeviation: false,
      bidValidityDays: '30',
      bidderIcvType: 'service_provider',
      bidderIcvScore: '70.3',
      icvCertificateExpiry: '2027-12-31',
      isLocalManufacturer: false,
      prequalification: 'partial',
      localSourcing: 'no',
      documents: ANSWERED.documents,
      additionalDocuments: ANSWERED.additionalDocuments,
    });

    expect(bidFormValueOf(EMPTY_BID)).toEqual({
      biddingAs: null,
      specialInstructions: '',
      hasTechnicalDeviation: null,
      bidValidityDays: '',
      bidderIcvType: null,
      bidderIcvScore: '',
      icvCertificateExpiry: null,
      isLocalManufacturer: null,
      prequalification: null,
      localSourcing: null,
      documents: [],
      additionalDocuments: [],
    });
  });

  it('keeps a "No" apart from nothing: false is an answer', () => {
    expect(bidFormValueOf({ ...EMPTY_BID, hasTechnicalDeviation: false, isLocalManufacturer: false })).toMatchObject({ hasTechnicalDeviation: false, isLocalManufacturer: false });
    expect(bidInputOf(bidFormValueOf({ ...EMPTY_BID, hasTechnicalDeviation: false }), 0)).toMatchObject({ hasTechnicalDeviation: false, isLocalManufacturer: null });
  });

  it('copes with an answer that carries no documents, or no additional ones', () => {
    expect(bidFormValueOf({ ...EMPTY_BID, documents: undefined as never }).documents).toEqual([]);
    expect(bidFormValueOf({ ...EMPTY_BID, additionalDocuments: undefined as never }).additionalDocuments).toEqual([]);
  });
});

describe('what is sent to save a bid', () => {
  it('is all ten answers, read from what was typed, with the version they were read at, the ids of the documents and the ids and types of the additional ones', () => {
    const typed: BidFormValue = { ...bidFormValueOf(ANSWERED), bidValidityDays: ' 45 ', bidderIcvScore: '70.30', specialInstructions: '  Deliver in two lots.  ' };

    expect(bidInputOf(typed, 3)).toEqual({
      version: 3,
      biddingAs: 'direct',
      specialInstructions: 'Deliver in two lots.',
      hasTechnicalDeviation: false,
      bidValidityDays: 45,
      bidderIcvType: 'service_provider',
      bidderIcvScore: 70.3,
      icvCertificateExpiry: '2027-12-31',
      isLocalManufacturer: false,
      prequalification: 'partial',
      localSourcing: 'no',
      documentIds: [31],
      additionalDocuments: [{ id: 32, documentTypeId: 5 }],
    });
  });

  it('sends nothing, not an empty text, for an answer that was cleared, and an empty list for documents that were all taken away', () => {
    const sent = bidInputOf(bidFormValueOf(EMPTY_BID), 0);

    expect(sent).toEqual({
      version: 0,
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
      documentIds: [],
      additionalDocuments: [],
    });
  });
});

describe('the principal part', () => {
  it('is shown as typed and sent whole, its documents by id and type and in order, and never by a file name', () => {
    const principal = {
      version: 2,
      icvType: 'goods_manufacturer',
      structure: 'joint_venture',
      icvScore: 55.5,
      documents: [
        { id: 41, documentTypeId: 4, documentType: 'Principal Quotation', contentType: 'application/pdf', size: 245_760 },
        { id: 42, documentTypeId: 5, documentType: 'Price Breakdown', contentType: 'application/vnd.ms-excel', size: 9000 },
      ],
    } as const;

    const form = principalFormValueOf(principal);
    expect(form).toEqual({ icvType: 'goods_manufacturer', structure: 'joint_venture', icvScore: '55.5', documents: principal.documents });
    expect(principalInputOf({ ...form, icvScore: '55.50' }, 2)).toEqual({
      version: 2,
      icvType: 'goods_manufacturer',
      structure: 'joint_venture',
      icvScore: 55.5,
      documents: [
        { id: 41, documentTypeId: 4 },
        { id: 42, documentTypeId: 5 },
      ],
    });
    expect(Object.keys(principal.documents[0])).not.toContain('fileName');
  });

  it('starts empty, at version 0', () => {
    expect(principalFormValueOf(EMPTY_PRINCIPAL)).toEqual({ icvType: null, structure: null, icvScore: '', documents: [] });
    expect(principalInputOf(principalFormValueOf(EMPTY_PRINCIPAL), 0)).toEqual({ version: 0, icvType: null, structure: null, icvScore: null, documents: [] });
  });
});

describe('the entries of the sheet that take a file', () => {
  it('are eight, one kind each, in the order of the sheet: six in the technical details and two in the bidder ICV', () => {
    expect(TECHNICAL_ENTRIES.map((entry) => entry.label)).toEqual([
      'Technical bid details',
      'Catalogue, drawing or datasheet',
      'Taziz invested supporting document',
      'Technical qualification statement',
      'Commercial qualification statement',
      'Power of attorney',
    ]);
    expect(ICV_ENTRIES.map((entry) => entry.label)).toEqual(['ICV certificate', 'Emiratization report, from MOHRE']);

    const kinds = [...TECHNICAL_ENTRIES, ...ICV_ENTRIES].map((entry) => entry.kind);
    expect(new Set(kinds).size).toBe(8);
  });
});

describe('the three long choices', () => {
  it('start with "Not answered", which is how an answer is cleared, and then say the sheet\'s own sentences', () => {
    for (const options of [LOCAL_MANUFACTURER_OPTIONS, PREQUALIFICATION_OPTIONS, LOCAL_SOURCING_OPTIONS]) {
      expect(options[0]).toEqual({ value: null, label: 'Not answered' });
    }
    expect(LOCAL_MANUFACTURER_OPTIONS.map((option) => option.value)).toEqual([null, true, false]);
    expect(PREQUALIFICATION_OPTIONS.map((option) => option.value)).toEqual([null, 'yes', 'partial', 'no']);
    expect(LOCAL_SOURCING_OPTIONS.map((option) => option.value)).toEqual([null, 'yes', 'partial', 'no']);
    expect(LOCAL_MANUFACTURER_OPTIONS[1].label).toBe('Yes, bidding as a local manufacturer (include Industrial License)');
    expect(LOCAL_SOURCING_OPTIONS[3].label).toBe('Not confirmed');
  });
});

describe('fileKindOf', () => {
  it.each([
    ['application/pdf', 'PDF'],
    ['image/png', 'Picture'],
    ['image/webp', 'Picture'],
    ['application/zip', 'Zip'],
    ['application/x-zip-compressed', 'Zip'],
    ['application/vnd.ms-excel', 'Excel'],
    ['application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', 'Excel'],
    ['application/msword', 'Word'],
    ['application/vnd.openxmlformats-officedocument.wordprocessingml.document', 'Word'],
    ['application/vnd.ms-powerpoint', 'PowerPoint'],
    ['application/vnd.openxmlformats-officedocument.presentationml.presentation', 'PowerPoint'],
    ['application/octet-stream', 'File'],
  ])('calls %s "%s"', (type, name) => {
    expect(fileKindOf(type)).toBe(name);
  });
});
