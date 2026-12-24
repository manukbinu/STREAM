/** Small helpers for specs that drive a rendered page the way a person does: by what they can read, not by how it is built. */

const norm = (text: string | null | undefined) => (text ?? '').replace(/\s+/g, ' ').trim();

/** The native input of the field whose label reads `label` (as a person would find it). */
export function fieldByLabel(root: ParentNode, label: string): HTMLInputElement | HTMLTextAreaElement {
  const found = [...root.querySelectorAll('label')].find((candidate) => norm(candidate.textContent).startsWith(label));
  if (!found) {
    throw new Error(`No label starting "${label}". Labels: ${[...root.querySelectorAll('label')].map((l) => norm(l.textContent)).join(' | ')}`);
  }

  const control = found.htmlFor ? found.ownerDocument.getElementById(found.htmlFor) ?? found.querySelector('input,textarea') : found.querySelector('input,textarea');
  if (!(control instanceof HTMLInputElement || control instanceof HTMLTextAreaElement)) {
    throw new Error(`The label "${label}" does not point at an input.`);
  }
  return control;
}

/** Types into a field. */
export function typeInto(control: HTMLInputElement | HTMLTextAreaElement, value: string): void {
  control.value = value;
  control.dispatchEvent(new Event('input', { bubbles: true }));
}

/** A button by what it says (its text, or its accessible name). */
export function buttonByName(root: ParentNode, name: string): HTMLButtonElement {
  const buttons = [...root.querySelectorAll('button')];
  const found = buttons.find((button) => norm(button.getAttribute('aria-label')) === name || norm(button.textContent) === name);
  if (!found) {
    throw new Error(`No button "${name}". Buttons: ${buttons.map((b) => norm(b.getAttribute('aria-label') ?? b.textContent)).join(' | ')}`);
  }
  return found;
}

/** The text a person would read in `root`, collapsed to single spaces. */
export function textOf(root: Element): string {
  return norm(root.textContent);
}

/** The same with a space between what stands in different elements ("SQ-26-00001 Original"): how a cell with a line under another is read. */
export function wordsOf(root: Element): string {
  const walker = root.ownerDocument.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  const words: string[] = [];
  while (walker.nextNode() !== null) {
    words.push(norm(walker.currentNode.textContent));
  }
  return words.filter(Boolean).join(' ');
}

/** The text of the page's heading of that level: an `<h1>`, or an element that says it is one (`role="heading" aria-level="1"`). */
export function headingText(root: ParentNode, level = 1): string | null {
  const heading = root.querySelector(`h${level}, [role="heading"][aria-level="${level}"]`);
  return heading ? norm(heading.textContent) : null;
}
