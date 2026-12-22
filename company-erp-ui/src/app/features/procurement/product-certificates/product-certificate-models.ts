import type { GroupReference } from '../product-groups/product-group-models';

/** A product certificate as the API sends it: a row of the list and the record itself. */
export interface ProductCertificate {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  /** What it certifies. A supplier is told it with the code and the name. */
  readonly description: string | null;
  /** The company's own note about it. It is never sent to a supplier. */
  readonly remarks: string | null;
  /** The main groups it is for. With no main group and no sub group, it is for every product. */
  readonly mainGroups: readonly GroupReference[];
  readonly subGroups: readonly GroupReference[];
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly version: number;
}

/** What the form sends. The two lists of groups are whole lists: a group that is left out is removed. */
export interface ProductCertificateInput {
  readonly code: string;
  readonly name: string;
  readonly description: string | null;
  readonly remarks: string | null;
  readonly mainGroupIds: readonly number[];
  readonly subGroupIds: readonly number[];
  readonly isActive: boolean;
}

/** A group as a list or a record names it: "1220 — Breathers". */
export const groupLabel = (group: GroupReference): string => `${group.number} — ${group.description}`;

/** How many groups a row names before it only counts the rest: a certificate can be for hundreds, and a row must stay a row. */
export const GROUPS_SHOWN = 2;

/** The groups of one kind as a row shows them: the first few by name, and how many more there are. */
export interface GroupSummary {
  readonly shown: readonly string[];
  readonly more: number;
}

/** One group over the limit is still shown, so that a row never says "+1 more" instead of the name. */
export function groupSummary(groups: readonly GroupReference[]): GroupSummary {
  const all = groups.length <= GROUPS_SHOWN + 1;
  return { shown: (all ? groups : groups.slice(0, GROUPS_SHOWN)).map(groupLabel), more: all ? 0 : groups.length - GROUPS_SHOWN };
}
