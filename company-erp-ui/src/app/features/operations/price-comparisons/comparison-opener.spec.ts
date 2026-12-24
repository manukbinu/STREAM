import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { ApiError } from '@erp/core';
import { PERMISSION_CHECKER } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { comparisonDetail, comparisonRfq } from '../../../../testing/comparison';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { ComparisonOpener } from './comparison-opener';
import { ComparisonsApi } from './comparisons-api';

const RFQ = { id: 7, number: 'RFQ-26-00007' };
const { create: CREATE, edit: EDIT } = OPERATIONS_PERMISSIONS.priceComparison;

describe('ComparisonOpener', () => {
  const rfq = vi.fn<ComparisonsApi['rfq']>();
  const create = vi.fn<ComparisonsApi['create']>();
  const navigate = vi.fn<Router['navigate']>();
  let allowed: (code: string) => boolean = () => true;
  let opener: ComparisonOpener;

  beforeEach(() => {
    allowed = () => true;
    rfq.mockReset().mockReturnValue(of(comparisonRfq(7)));
    create.mockReset().mockReturnValue(of(comparisonDetail()));
    navigate.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        { provide: ComparisonsApi, useValue: { rfq, create } },
        { provide: Router, useValue: { navigate } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
      ],
    });
    opener = TestBed.inject(ComparisonOpener);
  });

  const opened = () => navigate.mock.calls.map(([, extras]) => extras?.queryParams);

  it('makes the comparison of an RFQ that has none, and opens it to be worked on', async () => {
    expect(await opener.open(RFQ)).toBeNull();

    expect(create).toHaveBeenCalledExactlyOnceWith({ rfqId: 7 });
    expect(navigate).toHaveBeenCalledExactlyOnceWith(['/operations/price-comparisons'], { queryParams: { edit: 5 } });
  });

  it('opens the one it has: a draft to be changed, a completed one to be looked at', async () => {
    rfq.mockReturnValue(of(comparisonRfq(7, { comparisonId: 9, comparisonNumber: 'PC-26-00009', comparisonStatus: 'draft' })));
    await opener.open(RFQ);
    rfq.mockReturnValue(of(comparisonRfq(7, { comparisonId: 9, comparisonNumber: 'PC-26-00009', comparisonStatus: 'completed' })));
    await opener.open(RFQ);

    allowed = (code) => code !== EDIT;
    rfq.mockReturnValue(of(comparisonRfq(7, { comparisonId: 9, comparisonNumber: 'PC-26-00009', comparisonStatus: 'draft' })));
    await opener.open(RFQ);

    expect(opened()).toEqual([{ edit: 9 }, { view: 9 }, { view: 9 }]);
    expect(create).not.toHaveBeenCalled();
  });

  it('says that there is nothing to compare yet', async () => {
    rfq.mockReturnValue(of(comparisonRfq(7, { suppliersWithPrices: 0 })));
    expect(await opener.open(RFQ)).toBe('No supplier has given a price for RFQ-26-00007 yet. Put the prices into a supplier quotation first.');

    rfq.mockReturnValue(of(null));
    expect(await opener.open(RFQ)).toContain('No supplier has given a price');
    expect(create).not.toHaveBeenCalled();
    expect(navigate).not.toHaveBeenCalled();
  });

  it('says that a person may not add one', async () => {
    allowed = (code) => code !== CREATE;

    expect(await opener.open(RFQ)).toBe('RFQ-26-00007 has no price comparison yet, and you may not add one.');
    expect(create).not.toHaveBeenCalled();
  });

  it('opens the one that somebody else has made in the meantime', async () => {
    rfq.mockReturnValueOnce(of(comparisonRfq(7))).mockReturnValueOnce(of(comparisonRfq(7, { comparisonId: 11, comparisonNumber: 'PC-26-00011', comparisonStatus: 'draft' })));
    create.mockReturnValue(throwError(() => new ApiError(409, 'price_comparison.already_there', 'RFQ-26-00007 has PC-26-00011 already.')));

    expect(await opener.open(RFQ)).toBeNull();
    expect(opened()).toEqual([{ edit: 11 }]);
  });

  it('says why in the words of the server when it cannot be made or read', async () => {
    create.mockReturnValue(throwError(() => new ApiError(400, 'price_comparison.no_prices', 'Not valid.', { rfqId: ['No supplier has given a price for this RFQ.'] })));
    expect(await opener.open(RFQ)).toBe('No supplier has given a price for this RFQ.');

    // There is one, and this person may not see it.
    create.mockReturnValue(throwError(() => new ApiError(409, 'price_comparison.already_there', 'RFQ-26-00007 has a comparison already.')));
    expect(await opener.open(RFQ)).toBe('RFQ-26-00007 has a comparison already.');

    rfq.mockReturnValue(throwError(() => new ApiError(503, 'service.unavailable', 'The service is not available.')));
    expect(await opener.open(RFQ)).toBe('The service is not available.');
    expect(navigate).not.toHaveBeenCalled();
  });
});
