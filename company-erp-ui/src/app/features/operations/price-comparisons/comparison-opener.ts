import { Service, inject } from '@angular/core';
import { Router } from '@angular/router';
import { ApiError } from '@erp/core';
import { PERMISSION_CHECKER } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { ALREADY_THERE, comparisonRefusal } from './comparison-words';
import { ComparisonsApi } from './comparisons-api';

const RIGHTS = OPERATIONS_PERMISSIONS.priceComparison;

/**
 * Goes from an RFQ to the comparison of its prices: to the one it has, or to one that is made for it now. An RFQ has one comparison, so nobody has to know whether somebody has made it already.
 */
@Service()
export class ComparisonOpener {
  private readonly api = inject(ComparisonsApi);
  private readonly router = inject(Router);
  private readonly permissions = inject(PERMISSION_CHECKER);

  /** Null when the comparison is being opened; else why there is none to open, in words. */
  async open(rfq: { readonly id: number; readonly number: string }): Promise<string | null> {
    try {
      const found = await firstValueFrom(this.api.rfq(rfq.id));
      if (found !== null && found.comparisonId !== null) {
        return await this.show(found.comparisonId, found.comparisonStatus === 'draft');
      }
      if (found === null || found.suppliersWithPrices === 0) {
        return `No supplier has given a price for ${rfq.number} yet. Put the prices into a supplier quotation first.`;
      }
      if (!this.permissions.can(RIGHTS.create)) {
        return `${rfq.number} has no price comparison yet, and you may not add one.`;
      }

      return await this.make(rfq.id);
    } catch (error) {
      return comparisonRefusal(ApiError.from(error));
    }
  }

  private async make(rfqId: number): Promise<string | null> {
    try {
      return await this.show((await firstValueFrom(this.api.create({ rfqId }))).id, true);
    } catch (error) {
      const failure = ApiError.from(error);
      if (failure.code !== ALREADY_THERE) {
        throw failure;
      }

      // Somebody else has just made it: that one is opened.
      const theirs = await firstValueFrom(this.api.rfq(rfqId));
      if (theirs === null || theirs.comparisonId === null) {
        throw failure;
      }
      return this.show(theirs.comparisonId, theirs.comparisonStatus === 'draft');
    }
  }

  private async show(id: number, isDraft: boolean): Promise<null> {
    const mode = isDraft && this.permissions.can(RIGHTS.edit) ? 'edit' : 'view';
    await this.router.navigate(['/operations/price-comparisons'], { queryParams: { [mode]: id } });
    return null;
  }
}
