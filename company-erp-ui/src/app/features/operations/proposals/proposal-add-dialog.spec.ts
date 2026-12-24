import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ModalService, NotificationService } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel } from '../../../../testing/dom';
import { wordsUnder } from '../../../../testing/item-lines';
import { chooseFromLookup } from '../../../../testing/lookup';
import { proposalDetail } from '../../../../testing/proposal';
import { ProposalAddDialog } from './proposal-add-dialog';
import type { ProposalDetail } from './proposal-models';
import { ProposalsApi } from './proposals-api';

describe('ProposalAddDialog', () => {
  const findRfqs = vi.fn<ProposalsApi['findRfqs']>();
  const create = vi.fn<ProposalsApi['create']>();

  beforeEach(() => {
    findRfqs.mockReset().mockReturnValue(of([{ value: 7, label: 'RFQ-26-00001', description: 'Gaskets · Example Gas Operations' }]));
    create.mockReset().mockReturnValue(of(proposalDetail()));
    TestBed.configureTestingModule({ providers: [{ provide: ProposalsApi, useValue: { findRfqs, create, rfqById: () => of(null) } }] });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const rfq = () => fieldByLabel(dialog(), 'RFQ') as HTMLInputElement;

  async function open() {
    const ref = TestBed.inject(ModalService).open<ProposalAddDialog, ProposalDetail>(ProposalAddDialog, { title: 'New proposal', mode: 'create', size: 'md' });
    const closed = vi.fn();
    ref.closed.subscribe(closed);
    await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeInstanceOf(HTMLFormElement));
    return closed;
  }

  it('asks which RFQ, makes its proposal and closes with it', async () => {
    const closed = await open();
    expect(wordsUnder(rfq())).toBe('The RFQs with an approved cost sheet and no proposal yet.');
    await expectNoAxeViolations(dialog());

    await chooseFromLookup(dialog(), 'RFQ', 'gaskets', 'RFQ-26-00001');
    buttonByName(dialog(), 'Prepare proposal').click();

    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith(expect.objectContaining({ id: 3 })));
    expect(findRfqs).toHaveBeenCalledWith('gaskets');
    expect(create).toHaveBeenCalledExactlyOnceWith({ rfqId: 7 });
    expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toContain('PRP-26-00001 added.');
  });

  it('asks for one before anything is sent', async () => {
    await open();

    buttonByName(dialog(), 'Prepare proposal').click();
    await vi.waitFor(() => expect(rfq().getAttribute('aria-invalid')).toBe('true'));

    expect(create).not.toHaveBeenCalled();
  });

  it('says beside the field why there can be none', async () => {
    create.mockReturnValue(throwError(() => new ApiError(400, 'proposal.cost_sheet_open', 'Not valid.', { rfqId: ['CS-26-00001 is not approved yet.'] })));
    const closed = await open();

    await chooseFromLookup(dialog(), 'RFQ', 'gaskets', 'RFQ-26-00001');
    buttonByName(dialog(), 'Prepare proposal').click();

    await vi.waitFor(() => expect(wordsUnder(rfq())).toContain('CS-26-00001 is not approved yet.'));
    expect(closed).not.toHaveBeenCalled();
  });
});
