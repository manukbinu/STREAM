import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { FileDownloads } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { of } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { bidApi, enquiryPlan, enquirySender, enquirySupplier, rfqDetail } from '../../../../testing/rfq';
import { RfqForm } from './rfq-form';
import type { RfqDetail } from './rfq-models';
import { RfqsApi } from './rfqs-api';

const approved = (overrides: Partial<RfqDetail> = {}): RfqDetail => rfqDetail({ status: 'approved', isChangeable: false, version: 47, ...overrides });

describe('RfqForm: the Suppliers tab', () => {
  const get = vi.fn();
  const enquiryPlanCall = vi.fn();
  const saveEnquiryPlan = vi.fn();
  const sendEnquiry = vi.fn();
  const ask = vi.fn();

  beforeEach(() => {
    for (const mock of [get, enquiryPlanCall, saveEnquiryPlan, sendEnquiry]) {
      mock.mockReset();
    }
    enquiryPlanCall.mockReturnValue(of(enquiryPlan()));
    ask.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        {
          provide: RfqsApi,
          useValue: {
            address: () => '/api/v1/operations/rfqs',
            create: vi.fn(),
            update: vi.fn(),
            get,
            upload: vi.fn(),
            enquiryPlan: enquiryPlanCall,
            enquirySender: () => of(enquirySender()),
            saveEnquiryPlan,
            sendEnquiry,
            enquirySheetUrl: (rfqId: number, enquiryId: number) => `/api/v1/operations/rfqs/${rfqId}/enquiries/${enquiryId}/sheet`,
            customers: () => of([{ id: 11, code: 'SED-C001', name: 'Acme Energy LLC' }]),
            rfqTypes: () => of([{ id: 5, code: 'RFQ', name: 'Request for Quotation' }]),
            findItems: () => of([]),
            suppliersOfItem: () => of({ basis: null, suppliers: [] }),
            fileUrl: (rfqId: number, fileId: number) => `/api/v1/operations/rfqs/${rfqId}/files/${fileId}`,
            units: () => of([]),
            productGroups: () => of([]),
            certificates: () => of([]),
            nextItemCode: () => of(null),
            ...bidApi(),
          },
        },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
        { provide: FileDownloads, useValue: { save: vi.fn(), download: vi.fn() } },
        { provide: ConfirmService, useValue: { ask, askReason: vi.fn() } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const tab = (name: string) => [...dialog().querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((each) => textOf(each).startsWith(name)) as HTMLButtonElement | undefined;
  const tabNames = () => [...dialog().querySelectorAll('[role="tab"]')].map((each) => textOf(each).replace(/\d+$/, '').trim());
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);

  async function open(mode: 'edit' | 'view', record: RfqDetail) {
    const ref = TestBed.inject(ModalService).open<RfqForm, RfqDetail, RecordModalData<RfqDetail>>(RfqForm, {
      title: 'RFQ',
      mode,
      size: 'fullscreen',
      data: { id: record.id, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form, .reading')).not.toBeNull());
    const saved = vi.fn();
    ref.saved.subscribe(saved);
    return { ref, saved };
  }

  /** Types in the subject of the words every supplier is told, and waits until the tab has noticed that something is not saved. */
  async function changeSubject() {
    typeInto(fieldByLabel(dialog(), 'Subject'), 'Changed RFQ-26-00001');
    await vi.waitFor(() => expect(buttonByName(dialog(), 'Save').disabled).toBe(false));
  }

  async function showSuppliers() {
    (tab('Suppliers') as HTMLButtonElement).click();
    await vi.waitFor(() => expect(dialog().querySelector('erp-rfq-supplier-card')).not.toBeNull());
  }

  it.each([
    ['approved', approved(), true],
    ['sent', approved({ status: 'sent' }), true],
    ['a draft', rfqDetail(), false],
    ['waiting for approval', rfqDetail({ status: 'submitted', isChangeable: false }), false],
    ['returned', rfqDetail({ status: 'returned' }), false],
  ])('has a Suppliers tab for an RFQ that is %s: %s', async (_name, record, shown) => {
    await open('view', record);

    expect(tabNames().includes('Suppliers')).toBe(shown);
    expect(tabNames().slice(0, 3)).toEqual(['Details', 'Items', 'Files']);
  });

  it('has no Suppliers tab in the window that makes a new RFQ', async () => {
    const ref = TestBed.inject(ModalService).open<RfqForm, RfqDetail, RecordModalData<RfqDetail>>(RfqForm, { title: 'RFQ', mode: 'create', size: 'fullscreen', data: { id: null, record: null } });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());

    expect(tab('Suppliers')).toBeUndefined();
    expect(ref).toBeTruthy();
  });

  it('asks the server for the suppliers when the tab is shown, and not before', async () => {
    await open('view', approved());
    expect(enquiryPlanCall).not.toHaveBeenCalled();

    await showSuppliers();

    expect(enquiryPlanCall).toHaveBeenCalledExactlyOnceWith(7);
    expect([...dialog().querySelectorAll('erp-rfq-supplier-card .title')].map((title) => textOf(title))).toEqual(['SED-S003 · Example Supplies LLC', 'SED-S008 · Sample Trading FZE']);
  });

  it('is there in a window that was asked for editing and cannot be changed, which reads it', async () => {
    await open('edit', approved());

    expect(tab('Suppliers')).toBeDefined();
    await showSuppliers();
    expect(dialog().querySelector('.reading')).not.toBeNull();
  });

  it('shows the RFQ as sent, and tells the list, once the first enquiry has gone', async () => {
    sendEnquiry.mockReturnValue(of(enquiryPlan({ rfqStatus: 'sent', suppliers: [enquirySupplier(3, { status: 'sent', canBeSent: false, sentAt: '2026-12-13T09:41:00+00:00', sentByName: 'Ada Lovelace' }), enquirySupplier(8)] })));
    get.mockReturnValue(of(approved({ status: 'sent', version: 48 })));
    const { saved } = await open('view', approved());
    await showSuppliers();

    buttonByName(dialog(), 'Send to supplier SED-S003 · Example Supplies LLC').click();

    await vi.waitFor(() => expect(sendEnquiry).toHaveBeenCalled());
    await vi.waitFor(() => expect(get).toHaveBeenCalledWith(7));
    await vi.waitFor(() => expect(textOf(dialog().querySelector('.facts') as HTMLElement)).toContain('Sent'));
    expect(saved).toHaveBeenCalledWith(expect.objectContaining({ status: 'sent', version: 48 }));
    expect(toasts()).toContain('The enquiry was sent to supplier SED-S003 · Example Supplies LLC.');
  });

  it('does not read the RFQ again when what was done to the suppliers did not move it', async () => {
    saveEnquiryPlan.mockReturnValue(of(enquiryPlan({ version: 7 })));
    await open('view', approved());
    await showSuppliers();
    await changeSubject();

    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(saveEnquiryPlan).toHaveBeenCalled());
    await vi.waitFor(() => expect(toasts()).toContain('The suppliers are saved.'));
    expect(get).not.toHaveBeenCalled();
  });

  it('asks first, as it does for a field, when what was decided about the suppliers is not saved', async () => {
    const { ref } = await open('view', approved());
    await showSuppliers();
    await changeSubject();

    const closing = ref.requestClose();

    await vi.waitFor(() => expect(textOf(document.body)).toContain('Discard changes?'));
    buttonByName(document.body, 'Keep editing').click();
    expect(await closing).toBe(false);
    expect(document.querySelector('[role="dialog"]')).not.toBeNull();
  });

  it('closes without asking once what was decided is saved', async () => {
    saveEnquiryPlan.mockReturnValue(of(enquiryPlan({ version: 7 })));
    const { ref } = await open('view', approved());
    await showSuppliers();
    await changeSubject();
    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(toasts()).toContain('The suppliers are saved.'));

    expect(await ref.requestClose()).toBe(true);
  });

  it('has nothing an accessibility check can fault with the tab shown', async () => {
    await open('view', approved());
    await showSuppliers();

    await expectNoAxeViolations(dialog());
  });

});
