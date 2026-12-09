import { DestroyRef, Directive, TemplateRef, booleanAttribute, effect, inject, input, numberAttribute } from '@angular/core';
import { ModalRef, ModalRefImpl } from './modal-ref';
import { ModalSizing, type ContentModalSize } from './modal-sizing';

/**
 * Puts a template in the modal's footer, which stays in view while the body scrolls:
 *
 * ```html
 * <ng-template erpModalFooter>
 *   <erp-form-actions> ... </erp-form-actions>
 * </ng-template>
 * ```
 *
 * The content component is created inside the modal's body, so it cannot place anything in the footer by projection; this is how
 * it does. The template keeps its own context, so bindings and events work as written. (The form modal of Stage 4 does this for
 * the standard Save and Cancel footer.)
 */
@Directive({ selector: 'ng-template[erpModalFooter]' })
export class ModalFooter {
  constructor() {
    const template = inject<TemplateRef<unknown>>(TemplateRef);
    const ref = inject(ModalRef, { optional: true }) as ModalRefImpl | null;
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

/**
 * Marks the element that gets focus when the modal opens. Without it the first form field does, and in a read-only view the
 * first thing in the footer. Put it on the safe answer of a question. It can sit on a wrapper such as `erp-button`.
 */
@Directive({
  selector: '[erpModalAutofocus]',
  host: { '[attr.data-erp-modal-autofocus]': 'enabled() ? "" : null' },
})
export class ModalAutofocus {
  readonly enabled = input(true, { alias: 'erpModalAutofocus', transform: booleanAttribute });
}

/** Adds to the weight of the modal's content, for markup that is not a form field: `<div erpModalWeight="2">`. */
@Directive({ selector: '[erpModalWeight]' })
export class ModalWeight {
  readonly weight = input(1, { alias: 'erpModalWeight', transform: (value: unknown) => numberAttribute(value, 1) });

  constructor() {
    const sizing = inject(ModalSizing, { optional: true });
    effect((onCleanup) => {
      onCleanup(sizing?.register(this.weight()) ?? (() => undefined));
    });
  }
}

/** Says the modal's content needs at least a size, whatever it weighs: `<div erpModalMinSize="xl">` on a tab group or a table of lines. */
@Directive({ selector: '[erpModalMinSize]' })
export class ModalMinSize {
  readonly size = input.required<ContentModalSize>({ alias: 'erpModalMinSize' });

  constructor() {
    const sizing = inject(ModalSizing, { optional: true });
    effect((onCleanup) => {
      onCleanup(sizing?.requireAtLeast(this.size()) ?? (() => undefined));
    });
  }
}
