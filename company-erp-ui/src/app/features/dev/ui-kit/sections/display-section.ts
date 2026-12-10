import { Component, forwardRef, signal } from '@angular/core';
import {
  AddButton,
  Avatar,
  Button,
  Card,
  Carousel,
  CarouselSlide,
  EmptyState,
  ErrorPage,
  ExportButton,
  HasPermission,
  InitialsPipe,
  PERMISSION_CHECKER,
  Page,
  PageHeader,
  PlaceholderPage,
  StatusBadge,
  type AvatarSize,
  type ErrorPageKind,
  type PermissionChecker,
  type StatusTone,
} from '@erp/ui';

/** A picture that is always there: a small drawing, so the kit needs no file. */
const PICTURE =
  'data:image/svg+xml;utf8,' +
  encodeURIComponent(
    '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64"><defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1">' +
      '<stop offset="0" stop-color="#7c3aed"/><stop offset="1" stop-color="#0ea5e9"/></linearGradient></defs>' +
      '<rect width="64" height="64" fill="url(#g)"/><circle cx="32" cy="25" r="11" fill="#fff" opacity=".92"/>' +
      '<path d="M11 60c3-13 13-19 21-19s18 6 21 19z" fill="#fff" opacity=".92"/></svg>',
  );

/** Something that is not a picture, so the browser cannot show it: what an avatar does when its picture fails. (No request, so no error in the console.) */
const BROKEN_PICTURE = 'data:image/png;base64,bm90LWEtcGljdHVyZQ==';

/** The permissions this section pretends the person may or may not have. */
const EXPORT = 'demo.export';
const VIEW = 'demo.view';
const APPROVE = 'demo.approve';

/**
 * The UI kit's "display" cards: every component of the shared library's display group in every variant and state. Owned by that group;
 * the page (ui-kit.html) only places it.
 *
 * It plays the signed-in person's permissions for its own cards, so `*erpHasPermission` can be seen reacting to them.
 */
@Component({
  selector: 'erp-kit-display',
  imports: [
    AddButton,
    Avatar,
    Button,
    Card,
    Carousel,
    CarouselSlide,
    EmptyState,
    ErrorPage,
    ExportButton,
    HasPermission,
    InitialsPipe,
    Page,
    PageHeader,
    PlaceholderPage,
    StatusBadge,
  ],
  templateUrl: './display-section.html',
  styleUrl: './display-section.scss',
  providers: [{ provide: PERMISSION_CHECKER, useExisting: forwardRef(() => KitDisplaySection) }],
})
export class KitDisplaySection implements PermissionChecker {
  protected readonly sizes: readonly AvatarSize[] = ['sm', 'md', 'lg'];
  protected readonly badges: readonly { readonly tone: StatusTone; readonly label: string }[] = [
    { tone: 'neutral', label: 'Draft' },
    { tone: 'success', label: 'Active' },
    { tone: 'warning', label: 'Closing soon' },
    { tone: 'danger', label: 'Overdue' },
    { tone: 'info', label: 'Posted' },
  ];
  protected readonly errorKinds: readonly ErrorPageKind[] = ['not-found', 'forbidden', 'error', 'offline'];

  /** The names the initials are worked out from, including the awkward ones. */
  protected readonly names: readonly string[] = [
    'Ada Lovelace',
    'Ada Augusta King',
    'Admin',
    'x',
    '  Extra   spaces  ',
    'Émile Zola',
    '山田 太郎',
    '(Admin) User',
    '😀 Ada',
    '',
  ];

  protected readonly picture = PICTURE;
  protected readonly brokenPicture = BROKEN_PICTURE;

  protected readonly codes = { export: EXPORT, view: VIEW, approve: APPROVE };
  private readonly granted = signal<ReadonlySet<string>>(new Set());

  /** The part this section plays: the person has only what the switches below give them. */
  can(permission: string): boolean {
    return this.granted().has(permission);
  }

  protected has(permission: string): boolean {
    return this.granted().has(permission);
  }

  protected toggle(permission: string): void {
    this.granted.update((granted) => {
      const next = new Set(granted);
      if (!next.delete(permission)) {
        next.add(permission);
      }
      return next;
    });
  }
}
