import type { BadgeTone } from '@erp/ui';

/** The three levels of the list, as the server spells them: a main group holds sub groups, and a sub group holds product groups. */
export type ProductGroupLevel = 'main' | 'sub' | 'product';

/** The groups another group can sit under: a sub group sits under a main group, and a product group under a sub group. */
export type ParentLevel = 'main' | 'sub';

/** What each level is called on screen. */
export const LEVEL_LABELS: Readonly<Record<ProductGroupLevel, string>> = {
  main: 'Main group',
  sub: 'Sub group',
  product: 'Product group',
};

/** The colour of each level's badge: a kind of group, not a status. */
export const LEVEL_TONES: Readonly<Record<ProductGroupLevel, BadgeTone>> = {
  main: 'accent',
  sub: 'secondary',
  product: 'info',
};

/** The values of the list's type filter (the API's `level`): every type, then each on its own. */
export type LevelFilter = 'all' | ProductGroupLevel;

export const LEVEL_FILTER_OPTIONS: readonly { readonly value: LevelFilter; readonly label: string }[] = [
  { value: 'all', label: 'All types' },
  { value: 'main', label: 'Main groups' },
  { value: 'sub', label: 'Sub groups' },
  { value: 'product', label: 'Product groups' },
];

export const LEVEL_FILTER_VALUES: readonly LevelFilter[] = LEVEL_FILTER_OPTIONS.map((option) => option.value);

/** Another group, as a group names the one it sits under. It may be inactive or deleted: a group keeps naming the one it sat under. */
export interface GroupReference {
  readonly id: number;
  readonly number: string;
  readonly description: string;
}

/** A product group as the API sends it: a row of the list and the record itself. */
export interface ProductGroup {
  readonly id: number;
  readonly level: ProductGroupLevel;
  readonly number: string;
  readonly description: string;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly version: number;
  /** The group it sits under: its main group for a sub group, its sub group for a product group; none for a main group. */
  readonly parentId: number | null;
  /** The main group it belongs to: its own parent for a sub group, its sub group's parent for a product group; none for a main group. */
  readonly mainGroup: GroupReference | null;
  /** The sub group a product group sits under; none for the other two. */
  readonly subGroup: GroupReference | null;
}

export interface ProductGroupInput {
  readonly level: ProductGroupLevel;
  readonly number: string;
  readonly description: string;
  readonly parentId: number | null;
  readonly isActive: boolean;
}

/** A group a form can put another under: the active main groups and sub groups. A sub group says which main group it belongs to. */
export interface ProductGroupOption {
  readonly id: number;
  readonly level: ParentLevel;
  readonly number: string;
  readonly description: string;
  readonly mainGroup: GroupReference | null;
}

/** How much a remark of the import matters: a row that cannot be loaded is a warning, one that was loaded on a guess is to be checked, and the rest is only said. */
export type ImportSeverity = 'info' | 'check' | 'warning';

export interface ProductGroupImportRemark {
  /** The row of the sheet it is about, counting the heading as row 1. */
  readonly row: number;
  readonly number: string | null;
  readonly code: string;
  readonly severity: ImportSeverity;
  readonly message: string;
}

/** What reading an Excel list of product groups found, and, once it is imported, what was done. */
export interface ProductGroupImportResult {
  /** False for a check, which saves nothing; true once the groups are saved. */
  readonly committed: boolean;
  readonly rowsRead: number;
  readonly main: number;
  readonly sub: number;
  readonly product: number;
  readonly added: number;
  readonly changed: number;
  readonly unchanged: number;
  readonly refused: number;
  /** Groups the company has that the file does not list: they are left as they are. */
  readonly notInFile: number;
  /** The first of the remarks, as many as the server sends. */
  readonly remarks: readonly ProductGroupImportRemark[];
  /** All the remarks there are, which is more than `remarks` holds when the server sent only the first of them. */
  readonly remarksTotal: number;
}

/** A group named for a person: its number and what it is called. */
export const groupLabel = (group: { readonly number: string; readonly description: string }): string => `${group.number} — ${group.description}`;
