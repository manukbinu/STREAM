import { textOf, typeInto } from './dom';

const overlayOptions = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];

/** Waits until `done` is true, for at most `ms`. */
const until = (done: () => boolean, ms = 3000): Promise<void> =>
  new Promise<void>((resolve) => {
    const started = Date.now();
    const poll = () => (done() || Date.now() - started > ms ? resolve() : setTimeout(poll, 10));
    poll();
  });

/** The field that is named `name` for a screen reader (a cell of a table has no label of its own: its name says which line it is on), inside `root`. */
export function fieldNamed(root: ParentNode, name: string): HTMLInputElement {
  const found = [...root.querySelectorAll<HTMLInputElement>('input[aria-label]')].find((candidate) => candidate.getAttribute('aria-label') === name);
  if (found === undefined) {
    const names = [...root.querySelectorAll('input[aria-label]')].map((candidate) => candidate.getAttribute('aria-label'));
    throw new Error(`No field named "${name}". Fields: ${names.slice(0, 12).join(' | ')}${names.length > 12 ? ` | and ${names.length - 12} more` : ''}`);
  }
  return found;
}

/** The Manufacturer cell of line `line` (counting from 1) of the Manufacturer part numbers table inside `root`: the search where the manufacturer is chosen. */
export const manufacturerOfLine = (root: ParentNode, line: number): HTMLInputElement => fieldNamed(root, `Manufacturer of line ${line}`);

/** The cell of line `line` (counting from 1) for the number the column `label` ("Part number", "Model number", ...) is for. */
export const numberOfLine = (root: ParentNode, label: string, line: number): HTMLInputElement => fieldNamed(root, `${label} of line ${line}`);

/** The words under a field, which say what is wrong with it (or its hint): the line of its own that the field has beneath it. */
export function wordsUnder(field: HTMLInputElement): string {
  return textOf(field.closest('.field')?.querySelector('.message') ?? field);
}

/**
 * Chooses a manufacturer in the Manufacturer cell of line `line` as a person does: types `typed` into it, waits for what the server found to be offered (the search asks once the typing has
 * paused), and presses the option that says `option`.
 */
export async function chooseManufacturer(root: ParentNode, line: number, typed: string, option: string): Promise<void> {
  typeInto(manufacturerOfLine(root, line), typed);
  await until(() => overlayOptions().some((candidate) => textOf(candidate).includes(option)));

  const found = overlayOptions().find((candidate) => textOf(candidate).includes(option));
  if (found === undefined) {
    throw new Error(`No option "${option}" for line ${line}. Options: ${overlayOptions().map((candidate) => textOf(candidate)).join(' | ')}`);
  }
  found.click();
}

/** One line of the table as a person reads it: its place, what its Manufacturer cell says, and what each of its other cells says, in the order of the columns. */
export interface ReadLine {
  readonly number: string;
  readonly manufacturer: string;
  readonly numbers: readonly string[];
}

/**
 * The lines of the Manufacturer part numbers table inside `root` (or `root` itself, when it is the table), as they are read: the place of each line (Sl. no.), what its Manufacturer cell says, and the cells of the numbers (what a
 * field holds, or what a cell says when the table is only looked at). The cell of the button that takes a line away is not one of them.
 */
export function readLines(root: ParentNode): ReadLine[] {
  const read = (cell: Element): string => cell.querySelector('input')?.value ?? textOf(cell);
  // A window has other tables (the customers' numbers, the suppliers): the lines are the ones of the table of manufacturers, when `root` holds it among other things.
  const table = root.querySelector('erp-manufacturer-numbers') ?? root;
  return [...table.querySelectorAll('tbody tr')].map((row) => {
    const cells = [...row.querySelectorAll('th, td')];
    return {
      number: textOf(cells[0]),
      manufacturer: read(cells[1]),
      numbers: cells.slice(2).filter((cell) => cell.querySelector('button') === null).map(read),
    };
  });
}
