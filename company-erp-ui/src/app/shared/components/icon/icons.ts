import {
  LucideArrowLeft,
  LucideCheck,
  LucideCircleAlert,
  LucideCircleCheck,
  LucideCircleX,
  LucideCopyPlus,
  LucideDownload,
  LucideInfo,
  LucideLogOut,
  LucideMonitor,
  LucideMoon,
  LucidePencil,
  LucidePlus,
  LucidePrinter,
  LucideRefreshCw,
  LucideRotateCcw,
  LucideSave,
  LucideSearch,
  LucideSun,
  LucideTrash2,
  LucideTriangleAlert,
  LucideUndo2,
  LucideUpload,
  LucideX,
  type LucideIconData,
} from '@lucide/angular';

/**
 * Every icon the application can show. An icon is added here, by name, when a component needs it: that is what keeps the
 * bundle to the icons actually used, and what makes `IconName` a closed list the compiler checks.
 */
export const ICONS = {
  'arrow-left': LucideArrowLeft.icon,
  check: LucideCheck.icon,
  'circle-alert': LucideCircleAlert.icon,
  'circle-check': LucideCircleCheck.icon,
  'circle-x': LucideCircleX.icon,
  'copy-plus': LucideCopyPlus.icon,
  download: LucideDownload.icon,
  info: LucideInfo.icon,
  'log-out': LucideLogOut.icon,
  monitor: LucideMonitor.icon,
  moon: LucideMoon.icon,
  pencil: LucidePencil.icon,
  plus: LucidePlus.icon,
  printer: LucidePrinter.icon,
  'refresh-cw': LucideRefreshCw.icon,
  'rotate-ccw': LucideRotateCcw.icon,
  save: LucideSave.icon,
  search: LucideSearch.icon,
  sun: LucideSun.icon,
  'trash-2': LucideTrash2.icon,
  'triangle-alert': LucideTriangleAlert.icon,
  'undo-2': LucideUndo2.icon,
  upload: LucideUpload.icon,
  x: LucideX.icon,
} as const satisfies Record<string, LucideIconData>;

export type IconName = keyof typeof ICONS;

export const ICON_NAMES = Object.keys(ICONS) as readonly IconName[];
