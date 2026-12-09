import type { Signal } from '@angular/core';

/** What the library needs to know of a control from outside it: enough to find the one that should have the focus. */
export interface RegisteredControl {
  readonly invalid: Signal<boolean>;
  readonly isDisabled: Signal<boolean>;
  readonly isReadonly: Signal<boolean>;
  focus(options?: FocusOptions): void;
}

/** The attribute every control has on its host element, so that the controls inside a region can be found in the order of the page. */
export const CONTROL_ATTRIBUTE = 'data-erp-control';

const CONTROLS = new WeakMap<Element, RegisteredControl>();

export function registerControl(host: Element, control: RegisteredControl): () => void {
  CONTROLS.set(host, control);
  return () => CONTROLS.delete(host);
}

/** The control whose host element this is, if it is one of the library's. */
export function controlOf(host: Element): RegisteredControl | undefined {
  return CONTROLS.get(host);
}
