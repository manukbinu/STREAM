// A directive sits on the host of a shared component as often as on a native element (`<erp-icon-button erpTooltip="...">`), and the
// host of a shared component is not what a person points at or tabs to. These two helpers find what is.

const INTERACTIVE = 'button, a[href], input, select, textarea, [role="button"], [role="combobox"], [tabindex]:not([tabindex="-1"])';

/**
 * The element a person actually presses and tabs to: `host` itself when it is a control, else the first control inside it (the
 * `<button>` inside `erp-button`). This is where the `aria-*` of a trigger belongs and where focus goes back to.
 */
export function interactiveElementOf(host: HTMLElement): HTMLElement {
  return host.matches(INTERACTIVE) ? host : (host.querySelector<HTMLElement>(INTERACTIVE) ?? host);
}

/**
 * The element a panel is positioned against. A wrapper component such as `erp-icon-button` has `display: contents`, so it has no box
 * and measures as nothing at the corner of the page; the first element inside it that has a box is what is on screen.
 */
export function boxOf(host: HTMLElement): HTMLElement {
  let element = host;
  while (element.firstElementChild instanceof HTMLElement && getComputedStyle(element).display === 'contents') {
    element = element.firstElementChild;
  }
  return element;
}
