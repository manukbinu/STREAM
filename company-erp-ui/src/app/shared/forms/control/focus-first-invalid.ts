import { CONTROL_ATTRIBUTE, controlOf } from './control-registry';

/**
 * Moves focus to the first thing inside `root` that is invalid, in the order of the page, so that a person who pressed Save lands on
 * what has to change. A control of this library is asked to focus itself, when it is invalid and a person can use it; any other
 * element that says it is invalid (`aria-invalid="true"`, such as a select of another group) is focused as it is. Controls of both
 * kinds can be mixed: the first in the page wins. Returns whether it found something.
 */
export function focusFirstInvalid(root: ParentNode): boolean {
  for (const element of root.querySelectorAll<HTMLElement>(`[${CONTROL_ATTRIBUTE}], [aria-invalid="true"]`)) {
    const control = controlOf(element);
    if (control !== undefined) {
      if (control.invalid() && !control.isDisabled() && !control.isReadonly()) {
        control.focus();
        return true;
      }
    } else if (element.closest(`[${CONTROL_ATTRIBUTE}]`) === null) {
      // Not one of ours and not inside one: a control that says for itself that it is invalid. (Inside one of ours, it decides.)
      element.focus();
      return true;
    }
  }

  return false;
}
