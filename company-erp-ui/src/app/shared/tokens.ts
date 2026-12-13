// The injection tokens the application provides to the library, importable on their own as '@erp/ui/tokens'.
//
// `@erp/ui` is the whole component library, and a module that imports it is bundled with all of it: Angular components cannot be left
// out of a bundle one by one. Code that runs before the first page (the providers of the application) needs a token and nothing else,
// so it imports from here and the library stays in the pages that use it. Everything in this file is also exported from '@erp/ui'.

export {
  PERMISSION_CHECKER,
  PERMISSION_DENIED_BEHAVIOR,
  type DeniedBehavior,
  type PermissionChecker,
} from './permissions/permission';
export { FILE_EXPORTER, type ExportParams, type FileExporter } from './files/file-exporter';
export { DEFAULT_UI_TEXT, UI_TEXT, type UiText } from './ui-text';
