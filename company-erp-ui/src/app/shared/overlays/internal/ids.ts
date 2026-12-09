let next = 0;

/** A document-unique id for the parts that point at each other (`aria-controls`, `aria-describedby`, `aria-activedescendant`). */
export function uniqueId(prefix: string): string {
  return `${prefix}-${next++}`;
}
