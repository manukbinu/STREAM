import { DestroyRef, Directive, TemplateRef, inject } from '@angular/core';
import { DrawerRef, DrawerRefImpl } from './drawer-ref';

/**
 * Puts a template in the drawer's footer, which stays in view while the body scrolls:
 *
 * ```html
 * <ng-template erpDrawerFooter>
 *   <erp-form-actions> ... </erp-form-actions>
 * </ng-template>
 * ```
 *
 * The content component is created inside the drawer's body, so it cannot place anything in the footer by projection; this is how it does.
 * The template keeps its own context, so bindings and events work as written.
 */
@Directive({ selector: 'ng-template[erpDrawerFooter]' })
export class DrawerFooter {
  constructor() {
    const template = inject<TemplateRef<unknown>>(TemplateRef);
    const ref = inject(DrawerRef, { optional: true }) as DrawerRefImpl | null;
    if (ref === null) {
      return;
    }

    ref.footer.set(template);
    inject(DestroyRef).onDestroy(() => {
      if (ref.footer() === template) {
        ref.footer.set(null);
      }
    });
  }
}
