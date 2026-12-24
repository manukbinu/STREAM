import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { approvedCostSheet, costSheetDetail } from '../../../../testing/cost-sheet';
import { costSheetModal } from './cost-sheet-modal';
import { CostSheetsApi } from './cost-sheets-api';

describe('costSheetModal', () => {
  it('takes the whole window: it is a table of figures', () => {
    expect(costSheetModal.size).toBe('fullscreen');
  });

  it('is headed the same way in every state, because one is submitted, approved and taken back while its window is open, and says that one is deleted', () => {
    const header = costSheetModal.header;

    expect(header('edit', costSheetDetail())).toEqual({ title: 'Cost sheet', recordLabel: 'CS-26-00001', status: undefined });
    expect(header('view', approvedCostSheet())).toEqual({ title: 'Cost sheet', recordLabel: 'CS-26-00001', status: undefined });
    expect(header('view', costSheetDetail({ isDeleted: true }))).toMatchObject({ status: { label: 'Deleted', tone: 'neutral' } });
  });

  it('is read by its id', () => {
    const get = vi.fn<CostSheetsApi['get']>().mockReturnValue(of(costSheetDetail()));
    TestBed.configureTestingModule({ providers: [{ provide: CostSheetsApi, useValue: { get } }] });

    TestBed.runInInjectionContext(() => costSheetModal.load(9));

    expect(get).toHaveBeenCalledExactlyOnceWith(9);
  });
});
