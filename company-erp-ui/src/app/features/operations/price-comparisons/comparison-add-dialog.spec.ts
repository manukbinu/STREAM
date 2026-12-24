import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ModalService, NotificationService } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { comparisonDetail } from '../../../../testing/comparison';
import { buttonByName, fieldByLabel, textOf } from '../../../../testing/dom';
import { wordsUnder } from '../../../../testing/item-lines';
import { chooseFromLookup } from '../../../../testing/lookup';
import { ComparisonAddDialog } from './comparison-add-dialog';
import type { ComparisonDetail } from './comparison-models';
import { ComparisonsApi } from './comparisons-api';

describe('ComparisonAddDialog', () => {
  const findRfqs = vi.fn<ComparisonsApi['findRfqs']>();
  const create = vi.fn<ComparisonsApi['create']>();

  beforeEach(() => {
    findRfqs.mockReset().mockReturnValue(of([{ value: 7, label: 'RFQ-26-00001', description: 'Gaskets · 3 suppliers with prices' }]));
    create.mockReset().mockReturnValue(of(comparisonDetail()));
    TestBed.configureTestingModule({ providers: [{ provide: ComparisonsApi, useValue: { findRfqs, create, rfqById: () => of(null) } }] });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const rfq = () => fieldByLabel(dialog(), 'RFQ') as HTMLInputElement;

  async function open() {
    const ref = TestBed.inject(ModalService).open<ComparisonAddDialog, ComparisonDetail>(ComparisonAddDialog, { title: 'New price comparison', mode: 'create', size: 'md' });
    const closed = vi.fn();
    ref.closed.subscribe(closed);
    await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeInstanceOf(HTMLFormElement));
    return closed;
  }

  it('asks which RFQ, makes its comparison and closes with it', async () => {
    const closed = await open();
    await expectNoAxeViolations(dialog());

    await chooseFromLookup(dialog(), 'RFQ', 'gaskets', 'RFQ-26-00001');
    buttonByName(dialog(), 'Compare prices').click();

    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith(expect.objectContaining({ id: 5 })));
    expect(findRfqs).toHaveBeenCalledWith('gaskets');
    expect(create).toHaveBeenCalledExactlyOnceWith({ rfqId: 7 });
    expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('PC-26-00001 added.');
  });

  it('asks for one before anything is sent', async () => {
    await open();

    buttonByName(dialog(), 'Compare prices').click();
    await vi.waitFor(() => expect(rfq().getAttribute('aria-invalid')).toBe('true'));

    expect(create).not.toHaveBeenCalled();
  });

  it('says beside the field why there can be none', async () => {
    create.mockReturnValue(throwError(() => new ApiError(400, 'price_comparison.no_prices', 'Not valid.', { rfqId: ['No supplier has given a price for this RFQ.'] })));
    const closed = await open();

    await chooseFromLookup(dialog(), 'RFQ', 'gaskets', 'RFQ-26-00001');
    buttonByName(dialog(), 'Compare prices').click();

    await vi.waitFor(() => expect(wordsUnder(rfq())).toContain('No supplier has given a price for this RFQ.'));
    expect(closed).not.toHaveBeenCalled();
    expect(textOf(dialog())).toContain('Compare prices');
  });
});
