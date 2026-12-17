/**
 * The code of the supplier category that makes a supplier a manufacturer. Every company has the category (the server makes it with the company, and never lets it be deleted,
 * switched off or given another code), and a supplier whose category it is IS a manufacturer: that is all that tells a manufacturer from any other supplier.
 *
 * The server says so itself wherever it can (`isManufacturer` on a supplier and on the options of the categories), and a screen reads that. This is for the two screens of the
 * supplier categories themselves, whose rows do not say it: it is the one place the code is written in the application. (It is here and not in the core: nothing else needs it, and
 * what the core exports to start-up code is part of the first load.)
 */
export const MANUFACTURER_CATEGORY_CODE = 'MANUFACTURER';

/**
 * Whether a supplier category is the Manufacturer one: what the record says when it says (`isManufacturer`), otherwise its code, compared as the server compares it (without the
 * spaces round it, whatever the case).
 */
export function isManufacturerCategory(category: { readonly code: string; readonly isManufacturer?: boolean }): boolean {
  return category.isManufacturer ?? category.code.trim().toUpperCase() === MANUFACTURER_CATEGORY_CODE;
}
