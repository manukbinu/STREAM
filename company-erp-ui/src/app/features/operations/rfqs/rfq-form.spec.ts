import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { FileDownloads } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { chooseFile } from '../../../../testing/images';
import { bidApi, rfqBid } from '../../../../testing/rfq';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { RfqForm, sayAboutLines, whyNotChangeable } from './rfq-form';
import { rfqModal } from './rfq-modal';
import type { RfqDetail, RfqLineDetail, RfqStatus } from './rfq-models';
import { RfqsApi } from './rfqs-api';

const lineDetail = (id: number, overrides: Partial<RfqLineDetail> = {}): RfqLineDetail => ({
  id: 30 + id,
  lineNumber: id,
  customerLineReference: `${id}0`,
  itemId: 4,
  itemCode: 'SED-I004',
  itemName: 'Hex bolt M8',
  customerMaterialNumber: 'AE-100',
  description: `Hex bolt M8 x ${id}0`,
  quantity: 12.5,
  unitId: 2,
  unitCode: 'PCS',
  unitName: 'Pieces',
  requiredDate: '2026-12-15',
  specification: 'Stainless steel.',
  manufacturerName: 'Acme Fasteners',
  partNumber: 'AF-100',
  details: [{ label: 'Tag no.', value: 'P-101' }],
  certificates: [],
  suppliers: {
    basis: 'manufacturer',
    suppliers: [
      { id: 3, code: 'SED-S003', name: 'Example Supplies LLC' },
      { id: 8, code: 'SED-S008', name: 'Sample Trading FZE' },
    ],
  },
  ...overrides,
});

const RFQ: RfqDetail = {
  id: 7,
  number: 'RFQ-26-00001',
  status: 'draft',
  isChangeable: true,
  customerId: 11,
  customerCode: 'SED-C001',
  customerName: 'Acme Energy LLC',
  customerRfqNumber: '6000158172',
  rfqDate: '2026-12-01',
  title: 'Pumps for the plant',
  buyerName: 'Aisha',
  buyerEmail: 'aisha@acme.test',
  currency: 'USD',
  incoterm: 'DAP',
  incotermPlace: 'Abu Dhabi',
  shipTo: 'Mussafah yard',
  remarks: 'Urgent',
  createdByName: 'Aisha Khan',
  approverRoleName: null,
  returnReason: null,
  statusChangedAt: null,
  statusChangedByName: null,
  canApprove: false,
  submitProblems: [],
  lines: [lineDetail(1), lineDetail(2)],
  files: [{ id: 9, fileName: 'enquiry.pdf', contentType: 'application/pdf', size: 2048 }],
  import: null,
  bid: rfqBid(),
  branchId: 5,
  branchName: 'Stream Energy',
  isDeleted: false,
  createdAt: '2026-12-01T09:00:00Z',
  modifiedAt: null,
  version: 41,
};

/** The RFQ as it is once it is waiting for somebody, approved or sent: it cannot be changed. */
const fixed = (status: RfqStatus, overrides: Partial<RfqDetail> = {}): RfqDetail => ({ ...RFQ, status, isChangeable: false, ...overrides });

const refusal = (status: number, error: unknown) => throwError(() => new HttpErrorResponse({ status, error }));

describe('whyNotChangeable', () => {
  it('says where the RFQ stands, in its words', () => {
    expect(whyNotChangeable({ status: 'submitted', isDeleted: false })).toBe('This RFQ is waiting for approval, so it cannot be changed.');
    expect(whyNotChangeable({ status: 'approved', isDeleted: false })).toBe('This RFQ is approved, so it cannot be changed.');
    expect(whyNotChangeable({ status: 'sent', isDeleted: false })).toBe('This RFQ has been sent to the suppliers, so it cannot be changed.');
    expect(whyNotChangeable({ status: 'draft', isDeleted: true })).toBe('This RFQ is deleted, so it cannot be changed.');
  });
});

describe('sayAboutLines', () => {
  it('leaves a refusal that is about no line as it is', () => {
    const refused = { ok: false, fieldErrors: { title: ['Too long.'] } } as const;

    expect(sayAboutLines(refused)).toEqual({ result: refused, aboutLines: false });
    expect(sayAboutLines({ ok: false, message: 'Nope.' })).toEqual({ result: { ok: false, message: 'Nope.' }, aboutLines: false });
  });

  it('names a line by its place, from one, and puts what it says in sentences of their own', () => {
    const said = sayAboutLines({
      ok: false,
      fieldErrors: {
        title: ['Too long.'],
        'lines[0].description': ['Enter what the customer asks for.'],
        'lines[2].quantity': ['The quantity must be greater than zero.'],
        'lines[2].newItem.code': ['Another item already has this ID.'],
        lines: ['An RFQ can have at most 500 lines.'],
        fileIds: ['An RFQ can have at most 20 files.'],
      },
    });

    expect(said.aboutLines).toBe(true);
    expect(said.result).toEqual({
      ok: false,
      message: undefined,
      fieldErrors: {
        title: ['Too long.'],
        'Line 1': ['Line 1: Enter what the customer asks for.'],
        'Line 3': ['Line 3: The quantity must be greater than zero.', 'Line 3: Another item already has this ID.'],
        'The lines': ['An RFQ can have at most 500 lines.'],
        'The files': ['An RFQ can have at most 20 files.'],
      },
    });
  });
});

describe('RfqForm', () => {
  const create = vi.fn();
  const update = vi.fn();
  const upload = vi.fn();
  const customers = vi.fn();
  const findItems = vi.fn();
  const suppliersOfItem = vi.fn();
  const submit = vi.fn();
  const approve = vi.fn();
  const sendBack = vi.fn();
  const markChecked = vi.fn();
  const get = vi.fn();
  const askReason = vi.fn();
  let allowed: (code: string) => boolean = () => true;

  beforeEach(() => {
    allowed = () => true;
    create.mockReset();
    update.mockReset();
    upload.mockReset().mockReturnValue(of({ id: 11, fileName: 'new.pdf', contentType: 'application/pdf', size: 8 }));
    customers.mockReset().mockReturnValue(
      of([
        { id: 11, code: 'SED-C001', name: 'Acme Energy LLC' },
        { id: 12, code: 'SED-C002', name: 'Northwind Power' },
      ]),
    );
    findItems.mockReset().mockReturnValue(of([]));
    suppliersOfItem.mockReset().mockReturnValue(of({ basis: null, suppliers: [] }));
    submit.mockReset();
    approve.mockReset();
    sendBack.mockReset();
    markChecked.mockReset();
    get.mockReset();
    askReason.mockReset().mockResolvedValue('The quantity of line 2 is wrong.');
    TestBed.configureTestingModule({
      providers: [
        {
          provide: RfqsApi,
          useValue: {
            address: () => '/api/v1/operations/rfqs',
            create,
            update,
            upload,
            customers,
            rfqTypes: () => of([{ id: 5, code: 'RFQ', name: 'Request for Quotation' }, { id: 6, code: 'EOI', name: 'Expression of Interest' }]),
            findItems,
            suppliersOfItem,
            submit,
            approve,
            sendBack,
            markChecked,
            get,
            fileUrl: (rfqId: number, fileId: number) => `/api/v1/operations/rfqs/${rfqId}/files/${fileId}`,
            units: () => of([{ id: 2, code: 'PCS', name: 'Pieces' }]),
            productGroups: () => of([]),
            certificates: () => of([]),
            nextItemCode: () => of(null),
            ...bidApi(),
          },
        },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: FileDownloads, useValue: { save: vi.fn() } },
        { provide: ConfirmService, useValue: { ask: vi.fn(), askReason } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  /** The window on top: the small one over the RFQ's, while one is open. */
  const topDialog = () => [...document.querySelectorAll<HTMLElement>('[role="dialog"]')].at(-1) as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const hasText = (text: string) => textOf(dialog()).includes(text);
  const tab = (name: string) => [...dialog().querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((each) => textOf(each).startsWith(name)) as HTMLButtonElement;
  const selectedTab = () => textOf(dialog().querySelector('[role="tab"][aria-selected="true"]') as Element);
  /** The tabs, in order, by their names (a count beside a name is left off). */
  const tabNames = () => [...dialog().querySelectorAll('[role="tab"]')].map((each) => textOf(each).replace(/\s+\d+$/, ''));
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
  const alerts = () => [...dialog().querySelectorAll('[role="alert"] .message')].map((message) => textOf(message));
  const lineRows = () => [...dialog().querySelectorAll<HTMLElement>('erp-rfq-lines tbody tr')];

  async function open(mode: 'create' | 'edit' | 'view', record: RfqDetail | null = null) {
    const ref = TestBed.inject(ModalService).open<RfqForm, RfqDetail, RecordModalData<RfqDetail>>(RfqForm, {
      title: 'RFQ',
      mode,
      size: 'fullscreen',
      data: { id: record?.id ?? null, record },
    });
    // The window is a form, except one that was asked for editing and cannot be changed: it has nothing to submit.
    await vi.waitFor(() => expect(dialog().querySelector('form, .reading')).not.toBeNull());
    return ref;
  }

  const save = () => buttonByName(dialog(), 'Save').click();
  /** The buttons of the footer, but for the menu that prints and exports the RFQ, which has its own spec (rfq-form-export.spec.ts). */
  const buttons = () =>
    [...dialog().querySelectorAll('footer button')].filter((button) => !(button.getAttribute('aria-label') ?? '').startsWith('Print or export')).map((button) => textOf(button));

  describe('how it opens', () => {
    it('takes the whole window, and shows its number beside the title once it has one', () => {
      expect(rfqModal.size).toBe('fullscreen');
      expect(rfqModal.saveAndNew).toBeFalsy();
      expect(rfqModal.header('create', null)).toMatchObject({ title: 'New RFQ', recordLabel: undefined });
      expect(rfqModal.header('edit', RFQ)).toMatchObject({ title: 'Edit RFQ', recordLabel: 'RFQ-26-00001' });
      expect(rfqModal.header('view', RFQ)).toMatchObject({ title: 'RFQ', recordLabel: 'RFQ-26-00001' });
    });

    it('reads one that cannot be changed for what it is, whatever was asked for, and says when it is deleted', () => {
      expect(rfqModal.header('edit', fixed('submitted'))).toMatchObject({ title: 'RFQ', recordLabel: 'RFQ-26-00001' });
      expect(rfqModal.header('view', { ...RFQ, isDeleted: true }).status).toEqual({ label: 'Deleted', tone: 'neutral' });
      expect(rfqModal.header('view', RFQ).status).toBeUndefined();
    });

    it('reads the RFQ, a deleted one too, before it opens', async () => {
      const get = vi.fn().mockReturnValue(of(RFQ));
      TestBed.overrideProvider(RfqsApi, { useValue: { get } });

      const loaded = await lastValueFrom(TestBed.runInInjectionContext(() => rfqModal.load(7)));

      expect(get).toHaveBeenCalledWith(7);
      expect(loaded).toBe(RFQ);
    });
  });

  describe('a new RFQ', () => {
    it('has the tabs of the RFQ and of its bid, and says that its number is given when it is saved', async () => {
      await open('create');

      // The bid (docs/adr/0059) follows the RFQ's own tabs; the Suppliers tab comes last, once the RFQ is approved.
      expect(tabNames()).toEqual(['Details', 'Items', 'Files', 'Technical details', 'Bidder ICV', 'Principal documents']);
      expect(selectedTab()).toContain('Details');
      expect(hasText('The RFQ number is given when you save.')).toBe(true);
      // Nothing is known about an RFQ that does not exist yet.
      expect(hasText('Created by')).toBe(false);
      expect(buttons()).toEqual(['Cancel', 'Save']);
    });

    it('has the fields of its details, and says what a currency is', async () => {
      await open('create');

      for (const label of ['Customer', "Customer's RFQ number", 'RFQ date', 'Title', 'Buyer name', 'Buyer email', 'Currency', 'Incoterm', 'Incoterm place', 'Ship to', 'Remarks']) {
        expect(textOf(dialog()), label).toContain(label);
      }
      expect(hasText('Three letters, such as USD')).toBe(true);
    });

    it('offers the customers as "ID — name"', async () => {
      await open('create');

      const trigger = [...dialog().querySelectorAll<HTMLButtonElement>('button[role="combobox"]')].find((candidate) => textOf(candidate.closest('erp-select') as HTMLElement).startsWith('Customer')) as HTMLButtonElement;
      trigger.click();
      await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBe(2));

      expect([...document.querySelectorAll('.cdk-overlay-container [role="option"]')].map((option) => textOf(option))).toEqual(['SED-C001 — Acme Energy LLC', 'SED-C002 — Northwind Power']);
    });

    it('asks for the customer, and sends nothing without one', async () => {
      await open('create');

      save();

      // A select says it in its own words: they do not name the field.
      await vi.waitFor(() => expect(hasText('This field is required.')).toBe(true));
      expect(create).not.toHaveBeenCalled();
    });

    it('writes a currency in capitals, and wants three letters', async () => {
      await open('create');

      typeInto(field('Currency'), 'usd');
      await vi.waitFor(() => expect(field('Currency').value).toBe('USD'));

      typeInto(field('Currency'), 'us');
      save();
      await vi.waitFor(() => expect(hasText('A currency is three letters, such as USD.')).toBe(true));
    });

    it('checks the buyer\'s email address', async () => {
      await open('create');

      typeInto(field('Buyer email'), 'not an address');
      save();

      await vi.waitFor(() => expect(hasText('Enter a valid email address.')).toBe(true));
      expect(create).not.toHaveBeenCalled();
    });

    it('offers the RFQ types as "code — name" and sends the one chosen', async () => {
      create.mockReturnValue(of({ ...RFQ, id: 8, number: 'RFQ-26-00002' }));
      const ref = await open('create');
      await chooseOption(dialog(), 'Customer', 'SED-C002');
      await chooseOption(dialog(), 'RFQ type', 'EOI — Expression of Interest');

      save();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0]).toMatchObject({ customerId: 12, rfqTypeId: 6 });
    });

    it('sends what was typed, with what is blank left out, and both lists even though they are empty', async () => {
      create.mockReturnValue(of({ ...RFQ, id: 8, number: 'RFQ-26-00002' }));
      const ref = await open('create');
      await chooseOption(dialog(), 'Customer', 'SED-C002');
      typeInto(field("Customer's RFQ number"), ' 6000158173 ');
      typeInto(field('RFQ date'), '2026-12-02');
      typeInto(field('Title'), '  Valves  ');
      typeInto(field('Buyer email'), ' buyer@northwind.test ');
      typeInto(field('Currency'), 'eur');
      await vi.waitFor(() => expect(field('Currency').value).toBe('EUR'));

      save();
      const saved = await lastValueFrom(ref.closed);

      expect(create).toHaveBeenCalledOnce();
      expect(create.mock.calls[0][0]).toEqual({
        customerId: 12,
        rfqTypeId: null,
        customerRfqNumber: '6000158173',
        rfqDate: '2026-12-02',
        title: 'Valves',
        buyerName: null,
        buyerEmail: 'buyer@northwind.test',
        currency: 'EUR',
        incoterm: null,
        incotermPlace: null,
        shipTo: null,
        remarks: null,
        // The whole lists, empty: left out, the server would keep what it has, which for a new RFQ is the same, but it is never left to chance.
        lines: [],
        fileIds: [],
      });
      expect(saved?.number).toBe('RFQ-26-00002');
    });

    it('never sends its number: the server gives it', async () => {
      create.mockReturnValue(of({ ...RFQ, id: 8 }));
      const ref = await open('create');
      await chooseOption(dialog(), 'Customer', 'SED-C001');

      save();
      await lastValueFrom(ref.closed);

      expect(Object.keys(create.mock.calls[0][0])).not.toContain('number');
    });

    it('says the number it was given, when it has been saved', async () => {
      create.mockReturnValue(of({ ...RFQ, id: 8, number: 'RFQ-26-00002' }));
      const ref = await open('create');
      await chooseOption(dialog(), 'Customer', 'SED-C001');

      save();
      await lastValueFrom(ref.closed);

      expect(toasts()).toEqual(['RFQ-26-00002 added.']);
    });

    it('sends the line that was added in the small window, and the file that was sent ahead of it', async () => {
      create.mockReturnValue(of({ ...RFQ, id: 8 }));
      const ref = await open('create');
      await chooseOption(dialog(), 'Customer', 'SED-C001');

      // The lines, from the second tab.
      tab('Items').click();
      await vi.waitFor(() => expect(buttonByName(dialog(), 'Add line')).toBeTruthy());
      buttonByName(dialog(), 'Add line').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(2));
      typeInto(fieldByLabel(topDialog(), 'Description'), 'Gasket 80 mm');
      typeInto(fieldByLabel(topDialog(), 'Quantity'), '4');
      buttonByName(topDialog(), 'Save').click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="dialog"]').length).toBe(1));
      await vi.waitFor(() => expect(textOf(tab('Items'))).toBe('Items 1'));

      // The files, from the third.
      tab('Files').click();
      await vi.waitFor(() => expect(dialog().querySelector('input[type="file"]')).not.toBeNull());
      chooseFile(dialog(), new File(['%PDF-1.7'], 'new.pdf', { type: 'application/pdf' }));
      await vi.waitFor(() => expect(textOf(tab('Files'))).toBe('Files 1'));
      expect(upload).toHaveBeenCalledOnce();

      save();
      await lastValueFrom(ref.closed);

      const sent = create.mock.calls[0][0];
      expect(sent.customerId).toBe(11);
      expect(sent.fileIds).toEqual([11]);
      expect(sent.lines).toHaveLength(1);
      expect(sent.lines[0]).toEqual({
        customerLineReference: null,
        customerMaterialNumber: null,
        description: 'Gasket 80 mm',
        quantity: 4,
        unitId: null,
        requiredDate: null,
        specification: null,
        manufacturerName: null,
        partNumber: null,
        details: [],
        certificateIds: [],
      });
      // A line that is new has no id, and names no item when it has none: the server reads a missing key as "none", and never as "keep".
      expect(Object.keys(sent.lines[0])).not.toContain('id');
      expect(Object.keys(sent.lines[0])).not.toContain('itemId');
      expect(Object.keys(sent.lines[0])).not.toContain('newItem');
    });
  });

  describe('changing an RFQ', () => {
    it('shows what it holds, with the facts that cannot be typed above the fields', async () => {
      await open('edit', RFQ);

      expect(field("Customer's RFQ number").value).toBe('6000158172');
      expect(field('RFQ date').value).toBe('2026-12-01');
      expect(field('Title').value).toBe('Pumps for the plant');
      expect(field('Buyer name').value).toBe('Aisha');
      expect(field('Buyer email').value).toBe('aisha@acme.test');
      expect(field('Currency').value).toBe('USD');
      expect(field('Incoterm').value).toBe('DAP');
      expect(field('Incoterm place').value).toBe('Abu Dhabi');
      expect(field('Ship to').value).toBe('Mussafah yard');
      expect(field('Remarks').value).toBe('Urgent');
      expect(hasText('SED-C001 — Acme Energy LLC')).toBe(true);
      const facts = textOf(dialog().querySelector('erp-description-list') as Element);
      expect(facts).toContain('Draft');
      expect(facts).toContain('Aisha Khan');
      expect(facts).toContain('1 December 2026');
      expect(facts).toContain('Stream Energy');
      expect(hasText('The RFQ number is given when you save.')).toBe(false);
    });

    it('counts its lines and its files on their tabs', async () => {
      await open('edit', RFQ);

      expect(textOf(tab('Items'))).toBe('Items 2');
      expect(textOf(tab('Files'))).toBe('Files 1');
    });

    it('sends the whole RFQ with the version it was read at, its lines as they were and its files by id', async () => {
      update.mockReturnValue(of(RFQ));
      const ref = await open('edit', RFQ);

      typeInto(field('Title'), 'Pumps and valves');
      save();
      await lastValueFrom(ref.closed);

      expect(update).toHaveBeenCalledOnce();
      const [id, input] = update.mock.calls[0];
      expect(id).toBe(7);
      expect(input).toMatchObject({
        customerId: 11,
        customerRfqNumber: '6000158172',
        rfqDate: '2026-12-01',
        title: 'Pumps and valves',
        buyerName: 'Aisha',
        buyerEmail: 'aisha@acme.test',
        currency: 'USD',
        incoterm: 'DAP',
        incotermPlace: 'Abu Dhabi',
        shipTo: 'Mussafah yard',
        remarks: 'Urgent',
        fileIds: [9],
        version: 41,
      });
      expect(input.lines).toEqual([
        {
          id: 31,
          customerLineReference: '10',
          itemId: 4,
          customerMaterialNumber: 'AE-100',
          description: 'Hex bolt M8 x 10',
          quantity: 12.5,
          unitId: 2,
          requiredDate: '2026-12-15',
          specification: 'Stainless steel.',
          manufacturerName: 'Acme Fasteners',
          partNumber: 'AF-100',
          details: [{ label: 'Tag no.', value: 'P-101' }],
          certificateIds: [],
        },
        expect.objectContaining({ id: 32, itemId: 4, description: 'Hex bolt M8 x 20' }),
      ]);
      expect(toasts()).toEqual(['RFQ-26-00001 saved.']);
    });

    it('sends nothing of what is only there to be shown: no item name, no unit code, no supplier', async () => {
      update.mockReturnValue(of(RFQ));
      const ref = await open('edit', RFQ);

      typeInto(field('Title'), 'Changed');
      save();
      await lastValueFrom(ref.closed);

      const sent = JSON.stringify(update.mock.calls[0][1]);
      for (const shown of ['itemCode', 'itemName', 'unitCode', 'suppliers', 'SED-S003', 'Example Supplies', 'SED-I004', 'lineNumber', 'fileName', 'enquiry.pdf']) {
        expect(sent, shown).not.toContain(shown);
      }
    });

    it('sends the lines that are left, and the files that are left, as the whole lists', async () => {
      update.mockReturnValue(of(RFQ));
      const ref = await open('edit', RFQ);
      tab('Items').click();
      await vi.waitFor(() => expect(lineRows()).toHaveLength(2));
      buttonByName(dialog(), 'Delete, Line 1').click();
      await vi.waitFor(() => expect(lineRows()).toHaveLength(1));
      tab('Files').click();
      await vi.waitFor(() => expect(() => buttonByName(dialog(), 'Remove, enquiry.pdf')).not.toThrow());
      buttonByName(dialog(), 'Remove, enquiry.pdf').click();

      save();
      await lastValueFrom(ref.closed);

      const input = update.mock.calls[0][1];
      expect(input.lines.map((line: { id: number }) => line.id)).toEqual([32]);
      expect(input.fileIds).toEqual([]);
    });

    it('keeps a customer that is no longer offered, by its ID and name, and sends it', async () => {
      update.mockReturnValue(of(RFQ));
      const ref = await open('edit', { ...RFQ, customerId: 9, customerCode: 'SED-C009', customerName: 'Old Customer Ltd' });

      expect(hasText('SED-C009 — Old Customer Ltd')).toBe(true);
      save();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1].customerId).toBe(9);
    });

    it('shows its lines by their items and their suppliers by ID and name', async () => {
      await open('edit', RFQ);
      tab('Items').click();
      await vi.waitFor(() => expect(lineRows()).toHaveLength(2));

      const text = textOf(dialog().querySelector('erp-rfq-lines') as Element);
      expect(text).toContain('SED-I004 — Hex bolt M8');
      expect(text).toContain('SED-S003 · Example Supplies LLC');
      expect(text).toContain('SED-S008 · Sample Trading FZE');
    });
  });

  describe('leaving it', () => {
    const question = () => document.querySelector('[role="alertdialog"]') as HTMLElement | null;

    it('closes at once when nothing was changed', async () => {
      const ref = await open('edit', RFQ);

      buttonByName(dialog(), 'Cancel').click();

      expect(await lastValueFrom(ref.closed, { defaultValue: undefined })).toBeUndefined();
      expect(question()).toBeNull();
    });

    it('asks first when a line was taken away, as it does for a field that was typed in', async () => {
      await open('edit', RFQ);
      tab('Items').click();
      await vi.waitFor(() => expect(lineRows()).toHaveLength(2));
      buttonByName(dialog(), 'Delete, Line 1').click();

      buttonByName(dialog(), 'Cancel').click();

      await vi.waitFor(() => expect(question()).not.toBeNull());
      expect(textOf(question() as HTMLElement)).toContain('Discard changes?');
      buttonByName(question() as HTMLElement, 'Keep editing').click();
      await vi.waitFor(() => expect(question()).toBeNull());
      expect(lineRows()).toHaveLength(1);
    });

    it('asks first when a file was sent for it', async () => {
      await open('edit', RFQ);
      tab('Files').click();
      await vi.waitFor(() => expect(dialog().querySelector('input[type="file"]')).not.toBeNull());
      chooseFile(dialog(), new File(['%PDF-1.7'], 'new.pdf', { type: 'application/pdf' }));
      await vi.waitFor(() => expect(textOf(tab('Files'))).toBe('Files 2'));

      buttonByName(dialog(), 'Cancel').click();

      await vi.waitFor(() => expect(question()).not.toBeNull());
      buttonByName(question() as HTMLElement, 'Keep editing').click();
    });
  });

  describe('when the server refuses', () => {
    it('says that somebody else changed it, and keeps what was typed', async () => {
      update.mockReturnValue(refusal(409, { code: 'conflict.stale_record', detail: 'The record was changed by someone else. Reload it and try again.' }));
      await open('edit', RFQ);

      typeInto(field('Title'), 'Changed');
      save();

      await vi.waitFor(() => expect(alerts()).toContain('The record was changed by someone else. Reload it and try again.'));
      expect(field('Title').value).toBe('Changed');
      expect(dialog()).toBeTruthy();
    });

    it('says what the server says when the RFQ can no longer be changed', async () => {
      update.mockReturnValue(refusal(409, { code: 'rfq.not_changeable', detail: 'This RFQ is waiting for approval, so it cannot be changed.' }));
      await open('edit', RFQ);

      save();

      await vi.waitFor(() => expect(alerts()).toContain('This RFQ is waiting for approval, so it cannot be changed.'));
    });

    it('puts what is about a field beside the field', async () => {
      create.mockReturnValue(refusal(400, { code: 'validation_failed', errors: { customerId: ['Choose the customer.'], buyerEmail: ['Enter a valid email address.'] } }));
      await open('create');
      await chooseOption(dialog(), 'Customer', 'SED-C001');

      save();

      await vi.waitFor(() => expect(field('Customer\'s RFQ number')).toBeTruthy());
      await vi.waitFor(() => expect(hasText('Choose the customer.')).toBe(true));
      expect(hasText('Enter a valid email address.')).toBe(true);
    });

    it('names the line each refusal is about, and says what is wrong with the lines as a whole, above the form', async () => {
      update.mockReturnValue(
        refusal(400, {
          code: 'validation_failed',
          errors: {
            title: ['The title can have at most 200 characters.'],
            'lines[1].quantity': ['The quantity must be greater than zero.'],
            'lines[0].newItem.code': ['Enter the item ID.'],
            fileIds: ['An RFQ can have at most 20 files.'],
          },
        }),
      );
      await open('edit', RFQ);

      save();

      await vi.waitFor(() => expect(alerts()).toContain('Line 2: The quantity must be greater than zero.'));
      expect(alerts()).toEqual(expect.arrayContaining(['Line 1: Enter the item ID.', 'An RFQ can have at most 20 files.']));
      // The title is a field, so it says so beside itself and not in the alert.
      expect(alerts().join(' ')).not.toContain('The title can have at most 200 characters.');
      expect(hasText('The title can have at most 200 characters.')).toBe(true);
      // The tab of the lines says something in it is wrong, until the lines are changed.
      await vi.waitFor(() => expect(tab('Items').hasAttribute('data-error')).toBe(true));
    });

    it('goes to the tab of the details, and marks it, when Save finds a field in it wrong', async () => {
      await open('create');
      tab('Items').click();
      await vi.waitFor(() => expect(selectedTab()).toContain('Items'));

      save();

      await vi.waitFor(() => expect(selectedTab()).toContain('Details'));
      expect(tab('Details').hasAttribute('data-error')).toBe(true);
      expect(hasText('This field is required.')).toBe(true);
      // And the focus is on what has to be put right, which the person cannot see from the tab they were on.
      await vi.waitFor(() => expect(document.activeElement?.closest('erp-select')?.textContent).toContain('Customer'));
    });
  });

  describe('one that cannot be changed', () => {
    it.each([
      ['submitted', 'This RFQ is waiting for approval, so it cannot be changed.'],
      ['approved', 'This RFQ is approved, so it cannot be changed.'],
      ['sent', 'This RFQ has been sent to the suppliers, so it cannot be changed.'],
    ] as const)('is only read when it is %s, and says why', async (status, words) => {
      await open('view', fixed(status));

      expect(hasText(words)).toBe(true);
      // No Save: what can be changed in it is changed in the window it is opened for editing in, which Edit asks for.
      expect(buttons()).toEqual(['Edit', 'Close']);
    });

    it('shows its fields as plain values, and has no way to add, change or remove a line or a file', async () => {
      await open('view', fixed('submitted'));

      expect(dialog().querySelectorAll('input:not([type="checkbox"]), textarea').length).toBe(0);
      expect(hasText('Pumps for the plant')).toBe(true);
      tab('Items').click();
      await vi.waitFor(() => expect(lineRows()).toHaveLength(2));
      expect(hasText('Add line')).toBe(false);
      expect(dialog().querySelector('erp-rfq-lines button')).toBeNull();
      tab('Files').click();
      await vi.waitFor(() => expect(hasText('enquiry.pdf')).toBe(true));
      expect(dialog().querySelector('input[type="file"]')).toBeNull();
      expect(() => buttonByName(dialog(), 'Remove, enquiry.pdf')).toThrow();
    });

    it('does not say it cannot be changed when it can', async () => {
      await open('view', RFQ);

      expect(hasText('so it cannot be changed')).toBe(false);
    });

    it('is not offered for editing when it is deleted, though a draft', async () => {
      await open('view', { ...RFQ, isDeleted: true });

      expect(hasText('This RFQ is deleted, so it cannot be changed.')).toBe(true);
      expect(buttons()).toEqual(['Close']);
    });

    it('is opened for reading when it was asked for editing: every field is switched off, and there is nothing to save', async () => {
      await open('edit', fixed('submitted'));

      expect(hasText('This RFQ is waiting for approval, so it cannot be changed.')).toBe(true);
      expect(field('Title').value).toBe('Pumps for the plant');
      // Every field of the RFQ itself is switched off (the bid's are not: that is what the window is open for).
      for (const label of ["Customer's RFQ number", 'RFQ date', 'Title', 'Buyer name', 'Buyer email', 'Currency', 'Incoterm', 'Incoterm place', 'Ship to', 'Remarks']) {
        expect(field(label).disabled, label).toBe(true);
      }
      const customer = dialog().querySelector('erp-select button[role="combobox"]') as HTMLButtonElement;
      expect(customer.disabled || customer.getAttribute('aria-disabled') === 'true').toBe(true);
      tab('Items').click();
      await vi.waitFor(() => expect(lineRows()).toHaveLength(2));
      expect(hasText('Add line')).toBe(false);
      expect(dialog().querySelector('erp-rfq-lines button')).toBeNull();
      // Nothing to save for the RFQ itself, and no Cancel that would ask about changes that cannot be made: what there is to save is the bid, with a button of its own.
      expect(buttons()).toEqual(['Save bid details', 'Close']);
      expect(() => buttonByName(dialog(), 'Save')).toThrow();
    });

    it('is only closed, with nothing to save, for a person who may not edit RFQs', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.rfq.edit;
      await open('edit', fixed('submitted'));

      expect(buttons()).toEqual(['Close']);
      expect(hasText('You can still change')).toBe(false);
    });

    it('asks for no customers to choose from, and names its own', async () => {
      await open('edit', fixed('submitted'));

      expect(customers).not.toHaveBeenCalled();
      expect(hasText('SED-C001 — Acme Energy LLC')).toBe(true);
    });

    it('is closed by its Close button, without a question', async () => {
      const ref = await open('edit', fixed('approved'));

      buttonByName(dialog(), 'Close').click();

      expect(await lastValueFrom(ref.closed, { defaultValue: undefined })).toBeUndefined();
      expect(document.querySelector('[role="alertdialog"]')).toBeNull();
      expect(update).not.toHaveBeenCalled();
      expect(create).not.toHaveBeenCalled();
    });

    it('is the same when the RFQ is deleted and was asked for editing', async () => {
      await open('edit', { ...RFQ, isDeleted: true });

      expect(hasText('This RFQ is deleted, so it cannot be changed.')).toBe(true);
      expect(buttons()).toEqual(['Close']);
    });
  });

  describe('looking at one that can be changed', () => {
    it('offers Edit to a person who may edit, beside the way to submit it', async () => {
      await open('view', RFQ);

      expect(buttons()).toEqual(['Submit for approval', 'Edit', 'Close']);
    });

    it('offers only Close to a person who may not', async () => {
      allowed = (code) => code !== OPERATIONS_PERMISSIONS.rfq.edit;
      await open('view', RFQ);

      expect(buttons()).toEqual(['Close']);
    });

    it('shows everything it holds without asking for the customers', async () => {
      await open('view', RFQ);

      expect(hasText('SED-C001 — Acme Energy LLC')).toBe(true);
      expect(hasText('Pumps for the plant')).toBe(true);
      expect(customers).not.toHaveBeenCalled();
    });

    it('asks to be opened for editing when Edit is pressed', async () => {
      const ref = await open('view', RFQ);

      buttonByName(dialog(), 'Edit').click();

      expect(typeof (await lastValueFrom(ref.closed))).toBe('symbol');
    });
  });

  describe('what is never shown or sent', () => {
    it('offers nothing to send on the RFQ itself: what it holds says nothing of sending, exporting or printing, and the one way to do the last two is the menu of the window', async () => {
      await open('edit', RFQ);

      expect(textOf(dialog().querySelector('form') as HTMLElement)).not.toMatch(/\b(send|export|print)\b/i);
      expect(buttons()).toEqual(['Submit for approval', 'Cancel', 'Save']);
      expect([...dialog().querySelectorAll('footer button')].map((button) => button.getAttribute('aria-label') ?? textOf(button))).toContain('Print or export this RFQ');
    });
  });

  it('has no accessibility violations', async () => {
    await open('edit', RFQ);

    await expectNoAxeViolations(dialog());
  });

  it('has none with its lines and files in view', async () => {
    await open('edit', RFQ);
    tab('Items').click();
    await vi.waitFor(() => expect(lineRows()).toHaveLength(2));

    await expectNoAxeViolations(dialog());
  });

  it('has none when it is only being looked at', async () => {
    await open('view', fixed('sent'));

    await expectNoAxeViolations(dialog());
  });

  it('has none when it was asked for editing and cannot be changed', async () => {
    await open('edit', fixed('submitted'));

    await expectNoAxeViolations(dialog());
  });
});
