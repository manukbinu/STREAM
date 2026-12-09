// Finding what to focus when a modal opens. Plain DOM queries rather than the CDK's interactivity checker, which asks the browser
// for layout and so cannot be used where there is none (the unit tests run in jsdom).

const FIELDS = [
  'input:not([type="hidden"]):not([disabled])',
  'select:not([disabled])',
  'textarea:not([disabled])',
  '[contenteditable]:not([contenteditable="false"])',
  '[role="textbox"]',
  '[role="combobox"]',
].join(',');

const FOCUSABLE = `${FIELDS},button:not([disabled]),a[href],[tabindex]:not([tabindex="-1"])`;

const usable = (element: HTMLElement) => element.closest('[hidden],[inert],[aria-hidden="true"]') === null;

function first(root: ParentNode, selector: string): HTMLElement | null {
  return [...root.querySelectorAll<HTMLElement>(selector)].find(usable) ?? null;
}

/** The first form field inside `root`, in document order. */
export function firstField(root: ParentNode): HTMLElement | null {
  return first(root, FIELDS);
}

/** The first thing inside `root` that can take focus. */
export function firstFocusable(root: ParentNode): HTMLElement | null {
  return first(root, FOCUSABLE);
}

/** `element` itself if it takes focus, else the first thing inside it that does (a marker may sit on a wrapper such as `erp-button`). */
export function focusTargetWithin(element: HTMLElement): HTMLElement | null {
  return element.matches(FOCUSABLE) ? element : firstFocusable(element);
}
