// The public surface of the shared library's "records" group: opening one kind of record in the modal (view, edit, create), and keeping
// the address (`?view=` and `?edit=`) in step with it. shared/public-api.ts re-exports this file as '@erp/ui'.

export {
  RecordModals,
  defineRecordModal,
  injectRecordModal,
  type RecordModalContext,
  type RecordModalData,
  type RecordModalDefinition,
  type RecordModalHandle,
  type RecordModalOptions,
  type RecordModalRequest,
} from './record-modal';
export { RecordRouting, injectRecordRouting, type RecordRoutingOptions } from './record-routing';
export { RecordLink } from './record-link';
