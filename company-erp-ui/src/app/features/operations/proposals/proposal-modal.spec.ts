import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { proposalDetail, sentProposal } from '../../../../testing/proposal';
import { proposalModal } from './proposal-modal';
import { ProposalsApi } from './proposals-api';

describe('proposalModal', () => {
  it('takes the whole window: it is a table of items, with mails and files', () => {
    expect(proposalModal.size).toBe('fullscreen');
  });

  it('is headed the same way in every state, because one is sent, revised and finalised while its window is open, and says that one is deleted', () => {
    const header = proposalModal.header;

    expect(header('edit', proposalDetail())).toEqual({ title: 'Proposal', recordLabel: 'PRP-26-00001', status: undefined });
    expect(header('view', sentProposal())).toEqual({ title: 'Proposal', recordLabel: 'PRP-26-00001', status: undefined });
    expect(header('view', proposalDetail({ isDeleted: true }))).toMatchObject({ status: { label: 'Deleted', tone: 'neutral' } });
  });

  it('is read by its id', () => {
    const get = vi.fn<ProposalsApi['get']>().mockReturnValue(of(proposalDetail()));
    TestBed.configureTestingModule({ providers: [{ provide: ProposalsApi, useValue: { get } }] });

    TestBed.runInInjectionContext(() => proposalModal.load(9));

    expect(get).toHaveBeenCalledExactlyOnceWith(9);
  });
});
