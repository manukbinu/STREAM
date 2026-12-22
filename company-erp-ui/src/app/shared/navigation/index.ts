// The public surface of the shared library's "navigation" group. Everything the group exports to features is listed here, and
// shared/public-api.ts re-exports this file as '@erp/ui'. Components are added by the group's owner, one export line each.

export { NavMenu } from './nav-menu/nav-menu';
export type { NavNode, NavNodeKind } from './nav-menu/nav-model';
export { Breadcrumb, type BreadcrumbItem } from './breadcrumb/breadcrumb';
export { TABS, Tabs, type TabsHeight } from './tabs/tabs';
export { Tab, TabContent } from './tabs/tab';
export type { TabsOrientation } from './tabs/tab-keys';
