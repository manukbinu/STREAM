import { CONTROL_ATTRIBUTE, controlOf } from './control-registry';

/**
 * Fired on an element just before it is given the focus, so that whatever is keeping it out of sight can show it first: a tab that is not
 * selected cannot hold the focus. It bubbles, and is answered at once.
 */
export const REVEAL_EVENT = 'erp-reveal';

const reveal = (element: HTMLElement): void => {
  element.dispatchEvent(new CustomEvent(REVEAL_EVENT, { bubbles: true }));
};

/**
 * Moves focus to the first thing inside `root` that is invalid, in the order of the page, so that a person who pressed Save lands on
 * what has to change. A control of this library is asked to focus itself, when it is invalid and a person can use it; any other
 * element that says it is invalid (`aria-invalid="true"`, such as a select of another group) is focused as it is. Controls of both
 * kinds can be mixed: the first in the page wins. One inside a tab that is not shown has its tab selected first. Returns whether it
 * found something.
 */
export function focusFirstInvalid(root: ParentNode): boolean {
  for (const element of root.querySelectorAll<HTMLElement>(`[${CONTROL_ATTRIBUTE}], [aria-invalid="true"]`)) {
    const control = controlOf(element);
    if (control !== undefined) {
      if (control.invalid() && !control.isDisabled() && !control.isReadonly()) {
        reveal(element);
        control.focus();
        return true;
      }
    } else if (element.closest(`[${CONTROL_ATTRIBUTE}]`) === null) {
      // Not one of ours and not inside one: a control that says for itself that it is invalid. (Inside one of ours, it decides.)
      reveal(element);
      element.focus();
      return true;
    }
  }

  return false;
}
