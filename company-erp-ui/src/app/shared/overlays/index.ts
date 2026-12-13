// The public surface of the shared library's "overlays" group. Everything the group exports to features is listed here, and
// shared/public-api.ts re-exports this file as '@erp/ui'. Components are added by the group's owner, one export line each.

export { MAX_TOASTS, NotificationService, type Toast, type ToastOptions, type ToastTone } from './toast/notification-service';
export { Popover, type PopoverPlacement, type PopoverRole, type PopoverTrigger } from './popover/popover';
export { ToastHost } from './toast/toast-host';
export { Select, type SelectOption, type SelectSize, type SelectVariant } from './select/select';
export { MenuButton, type MenuButtonVariant, type MenuItem } from './menu-button/menu-button';
export { Tooltip, type TooltipPlacement } from './tooltip/tooltip';
export { DrawerService } from './drawer/drawer-service';
export { DrawerRef } from './drawer/drawer-ref';
export { injectDrawer } from './drawer/inject-drawer';
export { DrawerFooter } from './drawer/drawer-directives';
export type { DrawerConfig, DrawerHeader, DrawerSide, DrawerSize } from './drawer/drawer-types';
export { InboxBell, type InboxItem } from './inbox-bell/inbox-bell';
export { ExportMenu } from './export-menu/export-menu';
