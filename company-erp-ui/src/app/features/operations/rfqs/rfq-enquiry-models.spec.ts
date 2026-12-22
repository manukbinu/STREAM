import {
  BASIS_EXPLAINED,
  BASIS_LABELS,
  askedLineIds,
  canSendNow,
  draftOf,
  enquiryStatus,
  holdsRfqNumber,
  isLocked,
  planInputOf,
  quantityWords,
  sameDraft,
  suppliersAsked,
  uncoveredWords,
  type EnquiryLinePlan,
  type EnquirySupplierPlan,
  type RfqEnquiryPlan,
} from './rfq-enquiry-models';

const line = (id: number, number: number, overrides: Partial<EnquiryLinePlan> = {}): EnquiryLinePlan => ({
  rfqLineId: id,
  lineNumber: number,
  itemCode: `ITM-${id}`,
  description: `Line ${number}`,
  quantity: 10,
  unitCode: 'PCS',
  included: true,
  basis: 'item',
  certificateCodes: [],
  ...overrides,
});

const supplier = (id: number, code: string, overrides: Partial<EnquirySupplierPlan> = {}): EnquirySupplierPlan => ({
  supplierId: id,
  supplierCode: code,
  supplierName: `Supplier ${id} LLC`,
  enquiryId: null,
  status: 'not_planned',
  canBeSent: true,
  cannotBeSentBecause: null,
  sentAt: null,
  sentByName: null,
  attempts: 0,
  lastError: null,
  subject: 'Request for quotation RFQ-12',
  body: 'Please quote.',
  hasOwnText: false,
  hasSheet: false,
  lines: [line(1, 1), line(2, 2)],
  warnings: [],
  quotation: null,
  ...overrides,
});

const plan = (suppliers: readonly EnquirySupplierPlan[] = [supplier(7, 'S-007'), supplier(8, 'S-008', { status: 'sent', enquiryId: 31 })]): RfqEnquiryPlan => ({
  rfqStatus: 'approved',
  isOpen: true,
  canSend: true,
  subject: 'Request for quotation RFQ-12',
  body: 'Please quote.',
  replyBy: '2027-01-15',
  hasSavedText: false,
  defaultSubject: 'Request for quotation RFQ-12',
  defaultBody: 'Please quote.',
  suppliers,
  uncovered: [],
  version: 4,
});

describe('enquiryStatus', () => {
  it.each([
    ['not_planned', 'Not saved yet', 'neutral'],
    ['not_sent', 'Not sent yet', 'info'],
    ['sending', 'Sending', 'warning'],
    ['sent', 'Sent', 'success'],
    ['failed', 'Failed', 'danger'],
    ['undelivered', 'Could not be delivered', 'danger'],
  ])('says %s as "%s", in tone %s', (status, label, tone) => {
    expect(enquiryStatus(status)).toEqual({ label, tone });
  });

  it('shows a status it does not know as the server wrote it, and not as nothing', () => {
    expect(enquiryStatus('on_hold')).toEqual({ label: 'On hold', tone: 'neutral' });
  });
});

describe('the words', () => {
  it('says how a supplier was found, shortly and in full', () => {
    expect(BASIS_LABELS).toEqual({
      item: 'Item',
      manufacturer: 'Manufacturer',
      manufacturer_self: "The item's manufacturer",
      sub_group: 'Sub group',
      main_group: 'Main group',
    });
    expect(BASIS_EXPLAINED.item).toBe('Named on the item');
    expect(BASIS_EXPLAINED.manufacturer).toContain('manufacturer');
    expect(BASIS_EXPLAINED.manufacturer_self).toBe("The item's own manufacturer, asked directly");
    expect(BASIS_EXPLAINED.sub_group).toContain('sub group');
    expect(BASIS_EXPLAINED.main_group).toContain('main group');
  });

  it('says why nobody can be asked about a line', () => {
    expect(uncoveredWords('no_item')).toBe('No item yet');
    expect(uncoveredWords('no_supplier')).toBe('Nobody supplies it');
    expect(uncoveredWords('something_new')).toBe('something_new');
  });

  it('says a quantity without trailing zeros, with its unit when it has one', () => {
    expect(quantityWords(10, 'PCS')).toBe('10 PCS');
    expect(quantityWords(2.5, 'KG')).toBe('2.5 KG');
    expect(quantityWords(1234.5, null)).toBe('1,234.5');
    expect(quantityWords(0.12345, 'M')).toBe('0.1235 M');
  });
});

describe('isLocked', () => {
  it('is true for an enquiry that has gone or is going, and false for the others', () => {
    expect(isLocked({ status: 'sent' })).toBe(true);
    expect(isLocked({ status: 'sending' })).toBe(true);
    expect(isLocked({ status: 'undelivered' })).toBe(true);
    expect(isLocked({ status: 'failed' })).toBe(false);
    expect(isLocked({ status: 'not_sent' })).toBe(false);
    expect(isLocked({ status: 'not_planned' })).toBe(false);
  });
});

describe('the decision', () => {
  it('starts from the plan: every line the plan includes, the words each supplier has, and the day to reply by', () => {
    const draft = draftOf(plan([supplier(7, 'S-007', { hasOwnText: true, subject: 'Own RFQ-12', body: 'Own words', lines: [line(1, 1), line(2, 2, { included: false })] })]));

    expect(draft).toEqual({
      subject: 'Request for quotation RFQ-12',
      body: 'Please quote.',
      replyBy: '2027-01-15',
      suppliers: [{ supplierId: 7, included: [true, false], own: true, subject: 'Own RFQ-12', body: 'Own words' }],
    });
  });

  it('is the same decision when nothing was changed, and a different one when anything was', () => {
    const base = draftOf(plan());
    expect(sameDraft(base, draftOf(plan()))).toBe(true);
    expect(sameDraft(base, { ...base, subject: 'Other RFQ-12' })).toBe(false);
    expect(sameDraft(base, { ...base, body: 'Other' })).toBe(false);
    expect(sameDraft(base, { ...base, replyBy: null })).toBe(false);
    expect(sameDraft(base, { ...base, suppliers: [{ ...base.suppliers[0], included: [true, false] }, base.suppliers[1]] })).toBe(false);
    expect(sameDraft(base, { ...base, suppliers: [base.suppliers[0]] })).toBe(false);
  });

  it('counts a supplier\'s own words only while it has them', () => {
    const base = draftOf(plan());
    const withoutOwn = { ...base, suppliers: [{ ...base.suppliers[0], subject: 'Typed and then switched off', body: 'x' }, base.suppliers[1]] };
    expect(sameDraft(base, withoutOwn)).toBe(true);

    const own = { ...base, suppliers: [{ ...base.suppliers[0], own: true, subject: 'Own RFQ-12', body: 'Mine' }, base.suppliers[1]] };
    expect(sameDraft(base, own)).toBe(false);
    expect(sameDraft(own, { ...own, suppliers: [{ ...own.suppliers[0], body: 'Mine again' }, own.suppliers[1]] })).toBe(false);
  });

  it('says the lines a supplier is asked about', () => {
    const asked = plan([supplier(7, 'S-007')]);
    const draft = draftOf(asked);

    expect(askedLineIds(asked.suppliers[0], draft.suppliers[0])).toEqual([1, 2]);
    expect(askedLineIds(asked.suppliers[0], { ...draft.suppliers[0], included: [false, true] })).toEqual([2]);
    expect(askedLineIds(asked.suppliers[0], undefined)).toEqual([1, 2]);
  });

  it('counts the suppliers that are asked about something, and the ones whose enquiry has gone', () => {
    const held = plan([supplier(7, 'S-007'), supplier(8, 'S-008', { status: 'sent' }), supplier(9, 'S-009')]);
    const draft = draftOf(held);
    expect(suppliersAsked(held, draft)).toBe(3);

    const none = { ...draft, suppliers: [{ ...draft.suppliers[0], included: [false, false] }, draft.suppliers[1], draft.suppliers[2]] };
    expect(suppliersAsked(held, none)).toBe(2);
  });
});

describe('planInputOf', () => {
  it('sends the words, the day, the version and the suppliers with the lines they are asked about', () => {
    const held = plan([supplier(7, 'S-007'), supplier(9, 'S-009')]);
    const draft = draftOf(held);

    expect(planInputOf(held, { ...draft, subject: ' Request RFQ-12 ', body: ' Please. ', suppliers: [{ ...draft.suppliers[0], included: [true, false] }, draft.suppliers[1]] })).toEqual({
      version: 4,
      subject: 'Request RFQ-12',
      body: 'Please.',
      replyBy: '2027-01-15',
      suppliers: [
        { supplierId: 7, lineIds: [1], subject: null, body: null },
        { supplierId: 9, lineIds: [1, 2], subject: null, body: null },
      ],
    });
  });

  it('sends a supplier\'s own words as its own, and nothing for the words of one that has none', () => {
    const held = plan([supplier(7, 'S-007'), supplier(9, 'S-009')]);
    const draft = draftOf(held);
    const input = planInputOf(held, { ...draft, suppliers: [{ ...draft.suppliers[0], own: true, subject: ' Mine RFQ-12 ', body: ' Mine ' }, { ...draft.suppliers[1], subject: 'Typed, then off', body: 'x' }] });

    expect(input.suppliers).toEqual([
      { supplierId: 7, lineIds: [1, 2], subject: 'Mine RFQ-12', body: 'Mine' },
      { supplierId: 9, lineIds: [1, 2], subject: null, body: null },
    ]);
  });

  it('leaves out a supplier that is asked about no line, and one whose enquiry has gone or is going', () => {
    const held = plan([supplier(7, 'S-007'), supplier(8, 'S-008', { status: 'sent', enquiryId: 31 }), supplier(9, 'S-009', { status: 'sending', enquiryId: 32 }), supplier(10, 'S-010')]);
    const draft = draftOf(held);
    const input = planInputOf(held, { ...draft, suppliers: [{ ...draft.suppliers[0], included: [false, false] }, draft.suppliers[1], draft.suppliers[2], draft.suppliers[3]] });

    expect(input.suppliers.map((entry) => entry.supplierId)).toEqual([10]);
  });

  it('sends the day to reply by as nothing when there is none', () => {
    const held = plan([supplier(7, 'S-007')]);

    expect(planInputOf(held, { ...draftOf(held), replyBy: null }).replyBy).toBeNull();
  });
});

describe('holdsRfqNumber', () => {
  it('is true when the words hold the number, in any case, and false when they do not or there is no number', () => {
    expect(holdsRfqNumber('Request for quotation RFQ-2026-0012', 'RFQ-2026-0012')).toBe(true);
    expect(holdsRfqNumber('request rfq-2026-0012 please', 'RFQ-2026-0012')).toBe(true);
    expect(holdsRfqNumber('Request for quotation', 'RFQ-2026-0012')).toBe(false);
    expect(holdsRfqNumber('Anything', '')).toBe(false);
  });
});

describe('canSendNow', () => {
  it('is for an enquiry that has not gone, can be sent and asks about something', () => {
    expect(canSendNow(supplier(7, 'S-007'), 2)).toBe(true);
    expect(canSendNow(supplier(7, 'S-007', { status: 'failed' }), 2)).toBe(true);
    expect(canSendNow(supplier(7, 'S-007', { status: 'sent' }), 2)).toBe(false);
    // One that came back can be sent again, but on its own: with the rest it would only come back again.
    expect(canSendNow(supplier(7, 'S-007', { status: 'undelivered' }), 2)).toBe(false);
    expect(canSendNow(supplier(7, 'S-007', { canBeSent: false, cannotBeSentBecause: 'This supplier has no email address on record.' }), 2)).toBe(false);
    expect(canSendNow(supplier(7, 'S-007'), 0)).toBe(false);
  });
});
