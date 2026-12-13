import { textOf } from './dom';

/** The `erp-multi-select` whose label starts with `label`, inside `root`. */
export function multiSelectByLabel(root: ParentNode, label: string): HTMLElement {
  const found = [...root.querySelectorAll<HTMLElement>('erp-multi-select')].find((candidate) => textOf(candidate).startsWith(label));
  if (found === undefined) {
    throw new Error(`No multi-select labelled "${label}". Labels: ${[...root.querySelectorAll<HTMLElement>('erp-multi-select')].map((each) => textOf(each).slice(0, 30)).join(' | ')}`);
  }
  return found;
}

/** What a multi-select holds, as the words of its chips, in the order they are drawn. */
export function chipsOf(root: ParentNode, label: string): string[] {
  return [...multiSelectByLabel(root, label).querySelectorAll('li.chip')].map((chip) => textOf(chip));
}

const overlayOptions = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];

/** Waits until `done` is true, for at most a second. */
const until = (done: () => boolean): Promise<void> =>
  new Promise<void>((resolve) => {
    const started = Date.now();
    const poll = () => (done() || Date.now() - started > 1000 ? resolve() : setTimeout(poll, 10));
    poll();
  });

/** Turns on the option that says `option` in the multi-select whose label starts with `label`: opens its list in the overlay, presses the option, and closes the list again. */
export async function chooseMany(root: ParentNode, label: string, option: string): Promise<void> {
  const trigger = multiSelectByLabel(root, label).querySelector<HTMLButtonElement>('button[role="combobox"]');
  if (trigger === null) {
    throw new Error(`The multi-select "${label}" cannot be opened.`);
  }

  trigger.click();
  await until(() => overlayOptions().length > 0);
  const found = overlayOptions().find((candidate) => textOf(candidate).includes(option));
  if (found === undefined) {
    throw new Error(`No option "${option}" in "${label}". Options: ${overlayOptions().map((candidate) => textOf(candidate)).join(' | ')}`);
  }

  found.click();
  // The list stays open for the next choice. Shut, the page is as the next step expects it.
  trigger.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
  await until(() => overlayOptions().length === 0);
}

/** The words of the options a multi-select offers, which it shows when it is opened; it is closed again. */
export async function optionsOf(root: ParentNode, label: string): Promise<string[]> {
  const trigger = multiSelectByLabel(root, label).querySelector<HTMLButtonElement>('button[role="combobox"]');
  if (trigger === null) {
    throw new Error(`The multi-select "${label}" cannot be opened.`);
  }

  trigger.click();
  await until(() => overlayOptions().length > 0);
  const words = overlayOptions().map((candidate) => textOf(candidate));
  trigger.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
  await until(() => overlayOptions().length === 0);
  return words;
}
