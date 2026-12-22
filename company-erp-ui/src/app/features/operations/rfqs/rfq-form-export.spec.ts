import { TestBed } from '@angular/core/testing';
import { FileDownloads } from '@erp/core';
import { ConfirmService, ModalService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { of } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import { chooseFromExportMenu, exporterStub, hasExportMenu, menuEntries, openExportMenu } from '../../../../testing/export';
import { bidApi, rfqDetail, submittedRfq } from '../../../../testing/rfq';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { RfqForm } from './rfq-form';
import type { RfqDetail } from './rfq-models';
import { RfqsApi } from './rfqs-api';

const MENU = 'Print or export this RFQ';

describe('RfqForm: printing and exporting the RFQ', () => {
  const exporter = exporterStub();
  const withheld = new Set<string>();

  beforeEach(() => {
    withheld.clear();
    exporter.download.mockClear();
    exporter.openInNewTab.mockClear();
    TestBed.configureTestingModule({
      providers: [
        exporter.provider,
        {
          provide: RfqsApi,
          useValue: {
            address: () => '/api/v1/operations/rfqs',
            create: vi.fn(),
            update: vi.fn(),
            get: vi.fn(),
            upload: vi.fn(),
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
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => !withheld.has(code) } },
        { provide: FileDownloads, useValue: { save: vi.fn() } },
        { provide: ConfirmService, useValue: { ask: vi.fn(), askReason: vi.fn() } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const footer = () => dialog().querySelector('footer') as HTMLElement;
  const footerButtons = () => [...footer().querySelectorAll('button')].map((button) => button.getAttribute('aria-label') ?? textOf(button));

  async function open(mode: 'create' | 'edit' | 'view', record: RfqDetail | null) {
    TestBed.inject(ModalService).open<RfqForm, RfqDetail, RecordModalData<RfqDetail>>(RfqForm, {
      title: 'RFQ',
      mode,
      size: 'fullscreen',
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form, .reading')).not.toBeNull());
  }

  it('is offered in the window of a saved RFQ, before its other actions, whether it is being changed or only looked at', async () => {
    await open('edit', rfqDetail());
    expect(footerButtons()).toEqual([MENU, 'Submit for approval', 'Cancel', 'Save']);
    TestBed.inject(ModalService).closeAll();
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

    await open('view', submittedRfq());
    expect(footerButtons()).toEqual([MENU, 'Edit', 'Close']);
  });

  it('is offered in the window that reads an RFQ that was asked for editing and cannot be changed', async () => {
    await open('edit', submittedRfq());

    expect(dialog().querySelector('.reading')).not.toBeNull();
    expect(hasExportMenu(footer(), MENU)).toBe(true);
  });

  it('is not offered in the window that makes a new RFQ: there is nothing to print yet', async () => {
    await open('create', null);

    expect(hasExportMenu(footer(), MENU)).toBe(false);
  });

  it('offers Print and the two downloads', async () => {
    await open('view', rfqDetail());

    await openExportMenu(footer(), MENU);

    expect(menuEntries()).toEqual(['Print', 'Download PDF', 'Download Excel']);
  });

  it('prints this RFQ, and no other, in a tab of its own, with nothing asked of the server but the RFQ', async () => {
    await open('view', rfqDetail());

    await chooseFromExportMenu(footer(), MENU, 'Print');

    await vi.waitFor(() => expect(exporter.openInNewTab).toHaveBeenCalledTimes(1));
    expect(exporter.openInNewTab).toHaveBeenCalledWith('/api/v1/operations/rfqs/7/print', 'RFQ-26-00001.pdf', {});
  });

  it('downloads this RFQ as a PDF or as an Excel file, named by its number', async () => {
    await open('view', rfqDetail());

    await chooseFromExportMenu(footer(), MENU, 'Download Excel');

    await vi.waitFor(() => expect(exporter.download).toHaveBeenCalledTimes(1));
    expect(exporter.download).toHaveBeenCalledWith('/api/v1/operations/rfqs/7/export', 'RFQ-26-00001.xlsx', { format: 'xlsx' });
  });

  it('offers what the person may do, and nothing when they may do neither', async () => {
    withheld.add(OPERATIONS_PERMISSIONS.rfq.export);
    await open('view', rfqDetail());
    await openExportMenu(footer(), MENU);
    expect(menuEntries()).toEqual(['Print']);
    TestBed.inject(ModalService).closeAll();
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

    withheld.add(OPERATIONS_PERMISSIONS.rfq.print);
    await open('view', rfqDetail());
    expect(hasExportMenu(footer(), MENU)).toBe(false);
  });

  it('has nothing an accessibility check can fault with its menu open', async () => {
    await open('view', rfqDetail());
    await openExportMenu(footer(), MENU);

    await expectNoAxeViolations(document.body);
  });
});
