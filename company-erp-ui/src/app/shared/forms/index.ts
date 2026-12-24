// The public surface of the shared library's "forms" group. Everything the group exports to features is listed here, and
// shared/public-api.ts re-exports this file as '@erp/ui'. Components are added by the group's owner, one export line each.

export { ErpControl, type ControlSize } from './control/erp-control';
export { LIVE_CONTROLS, provideLiveControls } from './control/live-controls';
export { focusFirstInvalid } from './control/focus-first-invalid';

export {
  VALIDATION_MESSAGES,
  provideValidationMessages,
  type ValidationMessage,
  type ValidationMessageContext,
  type ValidationMessages,
} from './validation/validation-messages';
export { applyServerErrors, type ApplyServerErrorsOptions, type FieldErrors } from './validation/server-errors';

export { FormField } from './field/form-field';
export { TextInput, type TextInputMode, type TextInputType } from './text-input/text-input';
export { PasswordInput } from './password-input/password-input';
export { Checkbox } from './checkbox/checkbox';
export { Switch } from './switch/switch';
export { SegmentedControl, type SegmentedOption } from './segmented-control/segmented-control';
export { RadioGroup, type RadioGroupVariant, type RadioOption } from './radio-group/radio-group';
export { Radio } from './radio/radio';
export { Textarea } from './textarea/textarea';
export { ColorPicker, COLOR_PRESETS, type ColorPreset } from './color-picker';
export { Slider } from './slider';
export * from './image-upload';
export { FileUpload } from './file-upload/file-upload';
export { DatePicker } from './date-picker/date-picker';
export {
  addDays,
  addMonths,
  compareDates,
  daysBetween,
  daysInMonth,
  formatDate,
  isDateOnly,
  isLeapYear,
  isWithin,
  localDate,
  parseDate,
  rangeLabel,
  toDateOnly,
  type DateOnly,
  type DateParts,
  type DateStyle,
} from './date-picker/dates';
export { MultiSelect, type MultiSelectSearch, type MultiSelectVariant } from './multi-select/multi-select';
export { Lookup, type LookupOption, type LookupResolve, type LookupSearch, type LookupStatus } from './lookup/lookup';
export { FormGrid, FormSpan, type FormGridColumns } from './form-grid/form-grid';
export { FormSection } from './form-section/form-section';
export { FormModal } from './form-modal/form-modal';
export type { FormSaveHandler, FormSaveResult } from './form-modal/form-save-result';
/** A file's weight in words ("3.2 MB"), as the image upload says it. */
export { formatBytes } from './image-upload/image-info';
