import { Service, inject } from '@angular/core';
import { Router } from '@angular/router';
import { ApiError } from '@erp/core';
import { PERMISSION_CHECKER } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import type { CostSheetStatus } from './cost-sheet-models';
import { ALREADY_THERE, costSheetRefusal } from './cost-sheet-words';
import { CostSheetsApi } from './cost-sheets-api';

/** Goes from a price comparison to the cost sheet of its RFQ: one is made for it now, or, when somebody else has just made it, theirs is opened. An RFQ has one cost sheet. */
@Service()
export class CostSheetOpener {
  private readonly api = inject(CostSheetsApi);
  private readonly router = inject(Router);
  private readonly permissions = inject(PERMISSION_CHECKER);

  /** Null when the cost sheet is being opened; else why there is none to open, in words. */
  async prepare(rfqId: number): Promise<string | null> {
    try {
      const made = await firstValueFrom(this.api.create({ rfqId }));
      return await this.show(made.id, made.status);
    } catch (error) {
      const failure = ApiError.from(error);
      return failure.code === ALREADY_THERE ? this.openTheirs(rfqId, failure) : costSheetRefusal(failure);
    }
  }

  private async openTheirs(rfqId: number, refusal: ApiError): Promise<string | null> {
    try {
      const theirs = await firstValueFrom(this.api.rfq(rfqId));
      return theirs === null || theirs.costSheetId === null || theirs.costSheetStatus === null
        ? costSheetRefusal(refusal)
        : await this.show(theirs.costSheetId, theirs.costSheetStatus);
    } catch (error) {
      return costSheetRefusal(ApiError.from(error));
    }
  }

  private async show(id: number, status: CostSheetStatus): Promise<null> {
    const mode = (status === 'draft' || status === 'returned') && this.permissions.can(OPERATIONS_PERMISSIONS.costSheet.edit) ? 'edit' : 'view';
    await this.router.navigate(['/operations/cost-sheets'], { queryParams: { [mode]: id } });
    return null;
  }
}
