import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { ApiError } from '@erp/core';
import { PERMISSION_CHECKER } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { costSheetDetail, costSheetRfq } from '../../../../testing/cost-sheet';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { CostSheetOpener } from './cost-sheet-opener';
import type { CostSheetStatus } from './cost-sheet-models';
import { CostSheetsApi } from './cost-sheets-api';

describe('CostSheetOpener', () => {
  const rfq = vi.fn<CostSheetsApi['rfq']>();
  const create = vi.fn<CostSheetsApi['create']>();
  const navigate = vi.fn<Router['navigate']>();
  let allowed: (code: string) => boolean = () => true;
  let opener: CostSheetOpener;

  beforeEach(() => {
    allowed = () => true;
    rfq.mockReset();
    create.mockReset().mockReturnValue(of(costSheetDetail()));
    navigate.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        { provide: CostSheetsApi, useValue: { rfq, create } },
        { provide: Router, useValue: { navigate } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
      ],
    });
    opener = TestBed.inject(CostSheetOpener);
  });

  const opened = () => navigate.mock.calls.map(([, extras]) => extras?.queryParams);
  const alreadyThere = () => throwError(() => new ApiError(409, 'cost_sheet.already_there', 'RFQ-26-00007 has CS-26-00011 already.'));

  it('makes the cost sheet of an RFQ and opens it to be worked on', async () => {
    expect(await opener.prepare(7)).toBeNull();

    expect(create).toHaveBeenCalledExactlyOnceWith({ rfqId: 7 });
    expect(navigate).toHaveBeenCalledExactlyOnceWith(['/operations/cost-sheets'], { queryParams: { edit: 9 } });
    expect(rfq).not.toHaveBeenCalled();
  });

  it('opens it to be looked at for somebody who may add one and not change it', async () => {
    allowed = (code) => code !== OPERATIONS_PERMISSIONS.costSheet.edit;

    await opener.prepare(7);

    expect(opened()).toEqual([{ view: 9 }]);
  });

  it('opens the one that somebody else has made in the meantime, to be changed only while it can be', async () => {
    create.mockReturnValue(alreadyThere());
    for (const costSheetStatus of ['draft', 'returned', 'submitted', 'approved'] satisfies CostSheetStatus[]) {
      rfq.mockReturnValueOnce(of(costSheetRfq(7, { costSheetId: 11, costSheetNumber: 'CS-26-00011', costSheetStatus })));
      expect(await opener.prepare(7)).toBeNull();
    }

    expect(opened()).toEqual([{ edit: 11 }, { edit: 11 }, { view: 11 }, { view: 11 }]);
  });

  it('says that there is one the person may not see', async () => {
    create.mockReturnValue(alreadyThere());

    rfq.mockReturnValueOnce(of(null));
    expect(await opener.prepare(7)).toBe('RFQ-26-00007 has CS-26-00011 already.');
    rfq.mockReturnValueOnce(of(costSheetRfq(7)));
    expect(await opener.prepare(7)).toBe('RFQ-26-00007 has CS-26-00011 already.');
    expect(navigate).not.toHaveBeenCalled();
  });

  it('says why in the words of the server when it cannot be made or read', async () => {
    create.mockReturnValueOnce(throwError(() => new ApiError(422, 'cost_sheet.comparison_open', 'PC-26-00001 is being changed. Complete it first.')));
    expect(await opener.prepare(7)).toBe('PC-26-00001 is being changed. Complete it first.');

    create.mockReturnValueOnce(alreadyThere());
    rfq.mockReturnValueOnce(throwError(() => new ApiError(503, 'service.unavailable', 'The service is not available.')));
    expect(await opener.prepare(7)).toBe('The service is not available.');
    expect(navigate).not.toHaveBeenCalled();
  });
});
