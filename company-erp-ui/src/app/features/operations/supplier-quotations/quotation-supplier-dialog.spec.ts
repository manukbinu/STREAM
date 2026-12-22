import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ConfirmService, ModalService } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { chooseFromLookup } from '../../../../testing/lookup';
import { quotationDetail } from '../../../../testing/quotation';
import type { QuotationDetail } from './quotation-models';
import { QuotationSupplierDialog, type QuotationSupplierDialogData } from './quotation-supplier-dialog';
import { QuotationsApi } from './quotations-api';

const refusal = (status: number, code: string, message: string, errors: Record<string, string[]> = {}) => throwError(() => new ApiError(status, code, message, errors));

describe('QuotationSupplierDialog', () => {
  const supplierChoices = vi.fn<QuotationsApi['supplierChoices']>();
  const chooseSupplier = vi.fn<QuotationsApi['chooseSupplier']>();
  const ask = vi.fn<ConfirmService['ask']>();

  beforeEach(() => {
    supplierChoices.mockReset().mockReturnValue(of([{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC', wasAsked: true, quotationId: null, quotationNumber: null }]));
    chooseSupplier.mockReset().mockReturnValue(of(quotationDetail()));
    ask.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        { provide: QuotationsApi, useValue: { supplierChoices, chooseSupplier } },
        { provide: ConfirmService, useValue: { ask } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;

  async function open() {
    const ref = TestBed.inject(ModalService).open<QuotationSupplierDialog, QuotationDetail, QuotationSupplierDialogData>(QuotationSupplierDialog, {
      title: 'Supplier of SQ-26-00001',
      mode: 'edit',
      data: { quotationId: 5, rfqId: 7, rfqNumber: 'RFQ-26-00001' },
    });
    const closed = vi.fn();
    ref.closed.subscribe(closed);
    await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeInstanceOf(HTMLFormElement));
    return closed;
  }

  async function choose() {
    await chooseFromLookup(dialog(), 'Supplier', 'exa', 'Example Supplies LLC');
    buttonByName(dialog(), 'Choose').click();
  }

  it('searches the suppliers, those that were asked for the RFQ first, and closes with the quotation of the one that is chosen', async () => {
    const closed = await open();
    expect(textOf(dialog())).toContain('The suppliers that were asked for RFQ-26-00001 come first.');
    await expectNoAxeViolations(dialog());

    await choose();

    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith(expect.objectContaining({ id: 5 })));
    expect(supplierChoices).toHaveBeenCalledWith({ search: 'exa' }, 7);
    expect(chooseSupplier).toHaveBeenCalledExactlyOnceWith(5, 3, false);
    expect(ask).not.toHaveBeenCalled();
  });

  it('asks for one before anything is sent', async () => {
    await open();

    buttonByName(dialog(), 'Choose').click();
    await vi.waitFor(() => expect(dialog().querySelector('[aria-invalid="true"]')).toBeInstanceOf(HTMLElement));

    expect(chooseSupplier).not.toHaveBeenCalled();
  });

  it('asks once more when that supplier has a quotation already, and then moves the mails there', async () => {
    chooseSupplier
      .mockReturnValueOnce(refusal(409, 'supplier_quotation.supplier_has_one', 'SED-S003 · Example Supplies LLC already has SQ-26-00002 for RFQ-26-00001. The mails move there, and SQ-26-00001 is gone.'))
      .mockReturnValueOnce(of(quotationDetail({ id: 6, number: 'SQ-26-00002' })));
    const closed = await open();

    await choose();

    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith(expect.objectContaining({ id: 6 })));
    expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Move the mails to its quotation?', message: expect.stringContaining('already has SQ-26-00002') as string, confirmLabel: 'Move the mails' }));
    expect(chooseSupplier.mock.calls).toEqual([
      [5, 3, false],
      [5, 3, true],
    ]);
  });

  it('changes nothing when the person chooses another one after all', async () => {
    chooseSupplier.mockReturnValue(refusal(409, 'supplier_quotation.supplier_has_one', 'It has one.'));
    ask.mockResolvedValue(false);
    const closed = await open();

    await choose();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Nothing was changed. Choose another supplier, or move the mails.'));
    expect(chooseSupplier).toHaveBeenCalledTimes(1);
    expect(closed).not.toHaveBeenCalled();
  });

  it('says what is wrong beside the field, and what else it was refused for above it', async () => {
    chooseSupplier.mockReturnValueOnce(refusal(400, 'validation', 'x', { supplierId: ['This supplier is switched off.'] }));
    const closed = await open();
    await choose();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('This supplier is switched off.'));

    chooseSupplier.mockReturnValueOnce(refusal(409, 'supplier_quotation.supplier_already_chosen', 'Somebody has chosen the supplier of this quotation already.'));
    await chooseFromLookup(dialog(), 'Supplier', 'exam', 'Example Supplies LLC');
    buttonByName(dialog(), 'Choose').click();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Somebody has chosen the supplier of this quotation already.'));
    expect(closed).not.toHaveBeenCalled();
  });
});
