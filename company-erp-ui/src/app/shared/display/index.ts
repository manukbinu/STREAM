// The public surface of the shared library's "display" group. Everything the group exports to features is listed here, and
// shared/public-api.ts re-exports this file as '@erp/ui'. Components are added by the group's owner, one export line each.

export { Avatar, type AvatarSize, type AvatarTone } from './avatar/avatar';
export { InitialsPipe, initials } from './avatar/initials';
export { StatusBadge, type BadgeTone, type StatusTone } from './status-badge/status-badge';
export { EmptyState, type EmptyStateSize } from './empty-state/empty-state';
export { Page, type PageWidth } from './page/page';
export { PageHeader } from './page/page-header';
export { PlaceholderPage } from './placeholder-page/placeholder-page';
export { ErrorPage, type ErrorPageKind } from './error-page/error-page';
export { HasPermission, type PermissionMode } from './has-permission/has-permission';
export { Carousel, CarouselSlide } from './carousel/carousel';
