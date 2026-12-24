import { Service, inject } from '@angular/core';
import { Router } from '@angular/router';
import { ApiError } from '@erp/core';
import { PERMISSION_CHECKER } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import type { ProposalStatus } from './proposal-models';
import { ALREADY_THERE, proposalRefusal } from './proposal-words';
import { ProposalsApi } from './proposals-api';

/** Goes from an approved cost sheet to the proposal of its RFQ: one is made for it now, or, when somebody else has just made it, theirs is opened. An RFQ has one proposal. */
@Service()
export class ProposalOpener {
  private readonly api = inject(ProposalsApi);
  private readonly router = inject(Router);
  private readonly permissions = inject(PERMISSION_CHECKER);

  /** Null when the proposal is being opened; else why there is none to open, in words. */
  async prepare(rfqId: number): Promise<string | null> {
    try {
      const made = await firstValueFrom(this.api.create({ rfqId }));
      return await this.show(made.id, made.status);
    } catch (error) {
      const failure = ApiError.from(error);
      return failure.code === ALREADY_THERE ? this.openTheirs(rfqId, failure) : proposalRefusal(failure);
    }
  }

  private async openTheirs(rfqId: number, refusal: ApiError): Promise<string | null> {
    try {
      const theirs = await firstValueFrom(this.api.rfq(rfqId));
      return theirs === null || theirs.proposalId === null || theirs.proposalStatus === null ? proposalRefusal(refusal) : await this.show(theirs.proposalId, theirs.proposalStatus);
    } catch (error) {
      return proposalRefusal(ApiError.from(error));
    }
  }

  private async show(id: number, status: ProposalStatus): Promise<null> {
    const mode = status === 'draft' && this.permissions.can(OPERATIONS_PERMISSIONS.proposal.edit) ? 'edit' : 'view';
    await this.router.navigate(['/operations/proposals'], { queryParams: { [mode]: id } });
    return null;
  }
}
