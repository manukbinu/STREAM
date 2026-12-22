import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { quotationDetail } from '../../../../testing/quotation';
import { quotationModal } from './quotation-modal';
import { QuotationsApi } from './quotations-api';

describe('quotationModal', () => {
  it('takes the whole window: a quotation has items, mails and files', () => {
    expect(quotationModal.size).toBe('fullscreen');
  });

  it('is headed by what is done, with the number, and says that one is deleted', () => {
    const header = quotationModal.header;

    expect(header('create', null)).toMatchObject({ title: 'New supplier quotation', recordLabel: undefined });
    expect(header('edit', quotationDetail())).toMatchObject({ title: 'Edit supplier quotation', recordLabel: 'SQ-26-00001', status: undefined });
    expect(header('view', quotationDetail())).toMatchObject({ title: 'Supplier quotation', recordLabel: 'SQ-26-00001' });
    // A deleted one is only looked at, whichever way it was opened.
    expect(header('edit', quotationDetail({ isDeleted: true }))).toMatchObject({ title: 'Supplier quotation', status: { label: 'Deleted', tone: 'neutral' } });
  });

  it('is read by its id', () => {
    const get = vi.fn<QuotationsApi['get']>().mockReturnValue(of(quotationDetail()));
    TestBed.configureTestingModule({ providers: [{ provide: QuotationsApi, useValue: { get } }] });

    TestBed.runInInjectionContext(() => quotationModal.load(5));

    expect(get).toHaveBeenCalledExactlyOnceWith(5);
  });
});
