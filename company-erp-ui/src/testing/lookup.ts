import { fieldByLabel, textOf, typeInto } from './dom';

const overlayOptions = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];

/** Waits until `done` is true, for at most `ms`. */
const until = (done: () => boolean, ms = 3000): Promise<void> =>
  new Promise<void>((resolve) => {
    const started = Date.now();
    const poll = () => (done() || Date.now() - started > ms ? resolve() : setTimeout(poll, 10));
    poll();
  });

/**
 * Chooses `option` in the `erp-lookup` whose label starts with `label`, inside `root`, as a person does: types `typed` into it, waits for the server's answer to be offered
 * (the lookup asks once the typing has paused), and presses the option that says `option`.
 */
export async function chooseFromLookup(root: ParentNode, label: string, typed: string, option: string): Promise<void> {
  typeInto(fieldByLabel(root, label), typed);
  await until(() => overlayOptions().some((candidate) => textOf(candidate).includes(option)));

  const found = overlayOptions().find((candidate) => textOf(candidate).includes(option));
  if (found === undefined) {
    throw new Error(`No option "${option}" in "${label}". Options: ${overlayOptions().map((candidate) => textOf(candidate)).join(' | ')}`);
  }
  found.click();
}

/** The words of the options a lookup offers for what is typed (the lookup asks once the typing has paused), which are left on the screen. */
export async function lookupOptionsFor(root: ParentNode, label: string, typed: string): Promise<string[]> {
  typeInto(fieldByLabel(root, label), typed);
  await until(() => overlayOptions().length > 0);
  return overlayOptions().map((candidate) => textOf(candidate));
}
