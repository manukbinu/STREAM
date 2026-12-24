import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { comparisonDetail, completedComparison } from '../../../../testing/comparison';
import { comparisonModal } from './comparison-modal';
import { ComparisonsApi } from './comparisons-api';

describe('comparisonModal', () => {
  it('takes the whole window: every supplier is a column', () => {
    expect(comparisonModal.size).toBe('fullscreen');
  });

  it('is headed the same way in every state, because one is completed and taken back while its window is open, and says that one is deleted', () => {
    const header = comparisonModal.header;

    expect(header('edit', comparisonDetail())).toEqual({ title: 'Price comparison', recordLabel: 'PC-26-00001', status: undefined });
    expect(header('view', completedComparison())).toEqual({ title: 'Price comparison', recordLabel: 'PC-26-00001', status: undefined });
    expect(header('view', comparisonDetail({ isDeleted: true }))).toMatchObject({ status: { label: 'Deleted', tone: 'neutral' } });
  });

  it('is read by its id', () => {
    const get = vi.fn<ComparisonsApi['get']>().mockReturnValue(of(comparisonDetail()));
    TestBed.configureTestingModule({ providers: [{ provide: ComparisonsApi, useValue: { get } }] });

    TestBed.runInInjectionContext(() => comparisonModal.load(5));

    expect(get).toHaveBeenCalledExactlyOnceWith(5);
  });
});
