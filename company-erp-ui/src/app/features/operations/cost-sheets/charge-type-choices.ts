import { inject, type Signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, map, of } from 'rxjs';
import { ChargeTypesApi } from '../charge-types/charge-types-api';
import type { ChargeTypeChoice } from '../charge-types/charge-type-models';

/** The types a charge can be given. */
export interface OfferedChargeTypes {
  readonly types: readonly ChargeTypeChoice[];
  /** They could not be read: there is nothing to choose from, and that is said. */
  readonly failed: boolean;
}

/** The charge types on offer, asked for once by a cost sheet's window for itself and for the windows it opens. Undefined while they are on their way. Used in an injection context. */
export const injectChargeTypes = (): Signal<OfferedChargeTypes | undefined> =>
  toSignal(
    inject(ChargeTypesApi)
      .choices()
      .pipe(
        map((types): OfferedChargeTypes => ({ types, failed: false })),
        catchError(() => of<OfferedChargeTypes>({ types: [], failed: true })),
      ),
  );
