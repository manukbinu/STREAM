import { inject } from '@angular/core';
import { defineRecordModal } from '@erp/ui';
import { ProposalForm } from './proposal-form';
import type { ProposalDetail } from './proposal-models';
import { ProposalsApi } from './proposals-api';

/**
 * How a proposal opens: changed or looked at, in the whole window, because it is a table of items with its terms, its mails and its files (docs/adr/0015). It is never opened empty: one is made in a small
 * window of its own (`ProposalAddDialog`), or from an approved cost sheet, and then opened here.
 */
export const proposalModal = defineRecordModal<ProposalDetail, ProposalDetail>({
  component: ProposalForm,
  // A deleted one is read too, so that View works on a row of the Deleted filter.
  load: (id) => inject(ProposalsApi).get(id),
  // The same words in every state: a proposal is sent, revised and finalised while its window is open.
  header: (_mode, proposal) => ({
    title: 'Proposal',
    recordLabel: proposal?.number,
    status: proposal?.isDeleted ? { label: 'Deleted', tone: 'neutral' } : undefined,
  }),
  size: 'fullscreen',
});
