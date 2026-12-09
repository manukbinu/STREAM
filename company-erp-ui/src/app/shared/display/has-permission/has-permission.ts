import { Directive, TemplateRef, ViewContainerRef, computed, effect, inject, input, untracked } from '@angular/core';
import { PERMISSION_CHECKER } from '../../permissions/permission';

/** `any`: one of the permissions is enough. `all`: every one is needed. */
export type PermissionMode = 'any' | 'all';

/**
 * Shows a piece of the template only to a person who has the permission, and optionally something else to one who has not:
 *
 * ```html
 * <erp-add-button *erpHasPermission="'administration.basic.companies.company.create'" />
 *
 * <ng-container *erpHasPermission="['a.view', 'b.view']; mode: 'all'; else noAccess"> ... </ng-container>
 * <ng-template #noAccess><erp-empty-state heading="Not allowed" /></ng-template>
 * ```
 *
 * Several codes mean `any` of them (the person needs one) unless `mode: 'all'`. Asked for nothing (an empty list, no code) it shows
 * nothing: a missing requirement never grants.
 *
 * It follows the permissions while the page is open: it reads the application's `PERMISSION_CHECKER` as signals, so the piece appears
 * and goes when they change. This only hides things. The backend refuses what the person may not do, whatever the page shows.
 */
@Directive({ selector: '[erpHasPermission]' })
export class HasPermission {
  private readonly checker = inject(PERMISSION_CHECKER);
  private readonly template = inject<TemplateRef<unknown>>(TemplateRef);
  private readonly container = inject(ViewContainerRef);

  // The inputs carry the directive's own name, which is what makes `*erpHasPermission="code; mode: 'all'; else template"` work.

  /** One permission code, or several. */
  readonly erpHasPermission = input.required<string | readonly string[] | null | undefined>();
  /** `any` (the default): one of several codes is enough. `all`: every one is needed. */
  readonly erpHasPermissionMode = input<PermissionMode>('any');
  /** What is shown instead, to a person who may not. */
  readonly erpHasPermissionElse = input<TemplateRef<unknown> | null | undefined>(undefined);

  private readonly allowed = computed(() => {
    const required = this.erpHasPermission();
    const codes = required == null ? [] : typeof required === 'string' ? [required] : required;
    if (codes.length === 0) {
      return false;
    }
    return this.erpHasPermissionMode() === 'all' ? codes.every((code) => this.checker.can(code)) : codes.some((code) => this.checker.can(code));
  });

  /** What is on screen now, so a change that does not alter the outcome (another code that is also allowed) leaves it alone. */
  private shown: TemplateRef<unknown> | null = null;

  constructor() {
    effect(() => {
      const wanted = this.allowed() ? this.template : (this.erpHasPermissionElse() ?? null);
      // Drawing a view reads signals of its own; the directive has no business depending on them.
      untracked(() => this.show(wanted));
    });
  }

  private show(wanted: TemplateRef<unknown> | null): void {
    if (wanted === this.shown) {
      return;
    }

    this.container.clear();
    if (wanted !== null) {
      this.container.createEmbeddedView(wanted);
    }
    this.shown = wanted;
  }
}
