import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { ApiError } from '@erp/core';
import { PERMISSION_CHECKER } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { proposalDetail, proposalRfq } from '../../../../testing/proposal';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { ProposalOpener } from './proposal-opener';
import type { ProposalStatus } from './proposal-models';
import { ProposalsApi } from './proposals-api';

describe('ProposalOpener', () => {
  const rfq = vi.fn<ProposalsApi['rfq']>();
  const create = vi.fn<ProposalsApi['create']>();
  const navigate = vi.fn<Router['navigate']>();
  let allowed: (code: string) => boolean = () => true;
  let opener: ProposalOpener;

  beforeEach(() => {
    allowed = () => true;
    rfq.mockReset();
    create.mockReset().mockReturnValue(of(proposalDetail()));
    navigate.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        { provide: ProposalsApi, useValue: { rfq, create } },
        { provide: Router, useValue: { navigate } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
      ],
    });
    opener = TestBed.inject(ProposalOpener);
  });

  const opened = () => navigate.mock.calls.map(([, extras]) => extras?.queryParams);
  const alreadyThere = () => throwError(() => new ApiError(409, 'proposal.already_there', 'RFQ-26-00007 has PRP-26-00011 already.'));

  it('makes the proposal of an RFQ and opens it to be worked on', async () => {
    expect(await opener.prepare(7)).toBeNull();

    expect(create).toHaveBeenCalledExactlyOnceWith({ rfqId: 7 });
    expect(navigate).toHaveBeenCalledExactlyOnceWith(['/operations/proposals'], { queryParams: { edit: 3 } });
    expect(rfq).not.toHaveBeenCalled();
  });

  it('opens it to be looked at for somebody who may add one and not change it', async () => {
    allowed = (code) => code !== OPERATIONS_PERMISSIONS.proposal.edit;

    await opener.prepare(7);

    expect(opened()).toEqual([{ view: 3 }]);
  });

  it('opens the one that somebody else has made in the meantime, to be changed only while it can be', async () => {
    create.mockReturnValue(alreadyThere());
    for (const proposalStatus of ['draft', 'sent', 'finalised', 'not_accepted'] satisfies ProposalStatus[]) {
      rfq.mockReturnValueOnce(of(proposalRfq(7, { proposalId: 11, proposalNumber: 'PRP-26-00011', proposalStatus })));
      expect(await opener.prepare(7)).toBeNull();
    }

    expect(opened()).toEqual([{ edit: 11 }, { view: 11 }, { view: 11 }, { view: 11 }]);
  });

  it('says that there is one the person may not see', async () => {
    create.mockReturnValue(alreadyThere());

    rfq.mockReturnValueOnce(of(null));
    expect(await opener.prepare(7)).toBe('RFQ-26-00007 has PRP-26-00011 already.');
    rfq.mockReturnValueOnce(of(proposalRfq(7)));
    expect(await opener.prepare(7)).toBe('RFQ-26-00007 has PRP-26-00011 already.');
    expect(navigate).not.toHaveBeenCalled();
  });

  it('says why in the words of the server when it cannot be made or read', async () => {
    create.mockReturnValueOnce(throwError(() => new ApiError(400, 'proposal.cost_sheet_open', 'CS-26-00001 is not approved yet.')));
    expect(await opener.prepare(7)).toBe('CS-26-00001 is not approved yet.');

    create.mockReturnValueOnce(alreadyThere());
    rfq.mockReturnValueOnce(throwError(() => new ApiError(503, 'service.unavailable', 'The service is not available.')));
    expect(await opener.prepare(7)).toBe('The service is not available.');
    expect(navigate).not.toHaveBeenCalled();
  });
});
