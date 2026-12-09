import { inject } from '@angular/core';
import { ModalRef } from './modal-ref';

/**
 * The handle on the modal this component is inside. Call it in the constructor or a field initialiser, like `inject()`:
 *
 * ```ts
 * protected readonly modal = injectModal<CompanyFormData, Company>();
 * // modal.mode, modal.data, modal.setDirty(), modal.setBusy(), modal.close(company), ...
 * ```
 *
 * It throws when the component is not inside a modal, which is a programming error and the clearest way to say so.
 */
export function injectModal<TData = unknown, TResult = unknown>(): ModalRef<TResult, TData> {
  return inject(ModalRef) as ModalRef<TResult, TData>;
}
