/**
 * Fills in the `{name}` parts of one of the library's own texts (`UI_TEXT`): `formatText('Remove {label}', { label: 'Admin' })` is
 * "Remove Admin". The part is where the language wants it, which is why the texts are templates and not a word to put a number after.
 * A part that has no value is left as it was written, so a missing value shows instead of vanishing.
 */
export function formatText(template: string, values: Readonly<Record<string, string | number>>): string {
  return template.replace(/\{(\w+)\}/g, (part: string, name: string) => (Object.hasOwn(values, name) ? String(values[name]) : part));
}
