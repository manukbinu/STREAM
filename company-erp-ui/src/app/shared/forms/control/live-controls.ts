import { InjectionToken, type Provider } from '@angular/core';

/**
 * Whether the controls below are live even in a modal that only shows a record. A control in such a modal (`mode: 'view'`) is read-only, flat text,
 * because a view has nothing to save. A part of a view that is a place to work, not a record to read, is the exception: the Suppliers tab of an approved
 * RFQ is looked at in a view and is where its enquiries are decided and sent. It says so with `provideLiveControls()`, and the controls in it are
 * editable (or read-only, if it says so itself with `readonly`).
 */
export const LIVE_CONTROLS = new InjectionToken<boolean>('LIVE_CONTROLS', { factory: () => false });

/**
 * Makes the controls in this component's view, and in the components it uses, live in a modal that shows a record. Put it in the `providers` of the
 * component that is the place to work.
 *
 * ```ts
 * @Component({ providers: [provideLiveControls()], ... })
 * ```
 */
export function provideLiveControls(): Provider {
  return { provide: LIVE_CONTROLS, useValue: true };
}
