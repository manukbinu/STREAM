import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ModalService, NotificationService } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { costSheetDetail } from '../../../../testing/cost-sheet';
import { buttonByName, fieldByLabel } from '../../../../testing/dom';
import { wordsUnder } from '../../../../testing/item-lines';
import { chooseFromLookup } from '../../../../testing/lookup';
import { CostSheetAddDialog } from './cost-sheet-add-dialog';
import type { CostSheetDetail } from './cost-sheet-models';
import { CostSheetsApi } from './cost-sheets-api';

describe('CostSheetAddDialog', () => {
  const findRfqs = vi.fn<CostSheetsApi['findRfqs']>();
  const create = vi.fn<CostSheetsApi['create']>();

  beforeEach(() => {
    findRfqs.mockReset().mockReturnValue(of([{ value: 7, label: 'RFQ-26-00001', description: 'Gaskets · Example Gas Operations' }]));
    create.mockReset().mockReturnValue(of(costSheetDetail()));
    TestBed.configureTestingModule({ providers: [{ provide: CostSheetsApi, useValue: { findRfqs, create, rfqById: () => of(null) } }] });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const rfq = () => fieldByLabel(dialog(), 'RFQ') as HTMLInputElement;

  async function open() {
    const ref = TestBed.inject(ModalService).open<CostSheetAddDialog, CostSheetDetail>(CostSheetAddDialog, { title: 'New cost sheet', mode: 'create', size: 'md' });
    const closed = vi.fn();
    ref.closed.subscribe(closed);
    await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeInstanceOf(HTMLFormElement));
    return closed;
  }

  it('asks which RFQ, makes its cost sheet and closes with it', async () => {
    const closed = await open();
    expect(wordsUnder(rfq())).toBe('The RFQs with a completed price comparison and no cost sheet yet.');
    await expectNoAxeViolations(dialog());

    await chooseFromLookup(dialog(), 'RFQ', 'gaskets', 'RFQ-26-00001');
    buttonByName(dialog(), 'Prepare cost sheet').click();

    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith(expect.objectContaining({ id: 9 })));
    expect(findRfqs).toHaveBeenCalledWith('gaskets');
    expect(create).toHaveBeenCalledExactlyOnceWith({ rfqId: 7 });
    expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('CS-26-00001 added.');
  });

  it('asks for one before anything is sent', async () => {
    await open();

    buttonByName(dialog(), 'Prepare cost sheet').click();
    await vi.waitFor(() => expect(rfq().getAttribute('aria-invalid')).toBe('true'));

    expect(create).not.toHaveBeenCalled();
  });

  it('says beside the field why there can be none', async () => {
    create.mockReturnValue(throwError(() => new ApiError(400, 'cost_sheet.comparison_open', 'Not valid.', { rfqId: ['PC-26-00001 is not completed yet.'] })));
    const closed = await open();

    await chooseFromLookup(dialog(), 'RFQ', 'gaskets', 'RFQ-26-00001');
    buttonByName(dialog(), 'Prepare cost sheet').click();

    await vi.waitFor(() => expect(wordsUnder(rfq())).toContain('PC-26-00001 is not completed yet.'));
    expect(closed).not.toHaveBeenCalled();
  });
});
