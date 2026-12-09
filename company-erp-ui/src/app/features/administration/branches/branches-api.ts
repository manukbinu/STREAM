import { Service } from '@angular/core';
import { RecordsApi } from '../data/records-api';
import type { BranchDetail, BranchInput, BranchSummary } from './branch-models';

/** The branches of the company the person is working in: the company comes from the working-context header, never from here. */
@Service()
export class BranchesApi extends RecordsApi<BranchSummary, BranchDetail, BranchInput> {
  constructor() {
    super('branches');
  }
}
