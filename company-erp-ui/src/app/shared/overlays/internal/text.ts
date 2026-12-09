/**
 * Text as it is compared when someone searches or types ahead: no capitals and no accents, so "cafe" finds "Café" and "zurich" finds
 * "Zürich". Names in an ERP come from every language.
 */
export function normalizeText(value: string): string {
  return value.normalize('NFD').replace(/\p{M}/gu, '').toLocaleLowerCase();
}
