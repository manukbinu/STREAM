import type { IconName } from '../components/icon/icons';

/** One node of an `erp-tree`: what it is called, an icon, and what is under it. */
export interface TreeNode {
  /** Tells the node from every other and keeps it as itself when the tree changes. Unique in the tree. */
  readonly id: string;
  readonly label: string;
  readonly icon?: IconName;
  readonly children?: readonly TreeNode[];
  /** It can be reached with the keyboard and read, and cannot be chosen. */
  readonly disabled?: boolean;
}

/** A node as a row of the tree, once the branches that are closed have been left out. */
export interface TreeRow {
  readonly node: TreeNode;
  /** 0 for a node at the top. */
  readonly level: number;
  readonly parentId: string | null;
  /** Its place among the nodes beside it, from 1, and how many there are. */
  readonly position: number;
  readonly siblings: number;
  readonly expandable: boolean;
  readonly expanded: boolean;
}

/** The rows to draw: every node whose parents are all open, in the order of the tree. */
export function flattenTree(nodes: readonly TreeNode[], open: ReadonlySet<string>): readonly TreeRow[] {
  const rows: TreeRow[] = [];
  const walk = (level: number, parentId: string | null, list: readonly TreeNode[]) => {
    list.forEach((node, at) => {
      const expandable = (node.children?.length ?? 0) > 0;
      const expanded = expandable && open.has(node.id);
      rows.push({ node, level, parentId, position: at + 1, siblings: list.length, expandable, expanded });
      if (expanded) {
        walk(level + 1, node.id, node.children ?? []);
      }
    });
  };
  walk(0, null, nodes);
  return rows;
}

/** The id of every node that has something under it. */
export function branchIds(nodes: readonly TreeNode[]): readonly string[] {
  return nodes.flatMap((node) => ((node.children?.length ?? 0) > 0 ? [node.id, ...branchIds(node.children ?? [])] : []));
}

/** The branches that are open when nobody has opened or closed one: those above `levels` levels deep (0 is all closed). */
export function branchesOpenTo(nodes: readonly TreeNode[], levels: number, level = 0): readonly string[] {
  return level >= levels ? [] : nodes.flatMap((node) => ((node.children?.length ?? 0) > 0 ? [node.id, ...branchesOpenTo(node.children ?? [], levels, level + 1)] : []));
}

/** What a key asks of the tree, as the WAI-ARIA tree pattern has it. */
export type TreeMove =
  | { readonly kind: 'focus'; readonly index: number }
  | { readonly kind: 'open'; readonly id: string }
  | { readonly kind: 'close'; readonly id: string }
  | { readonly kind: 'open-siblings'; readonly ids: readonly string[] };

/**
 * What a navigation key does at row `at`: Down and Up go to the next and the previous row that is shown; Right opens a closed branch and, on an
 * open one, goes to its first row; Left closes an open branch and, on anything else, goes to the row above it in the tree; Home and End go to
 * the first and the last row; `*` opens every branch beside the row. Anything else is not a navigation key.
 */
export function moveInTree(key: string, rows: readonly TreeRow[], at: number): TreeMove | null {
  const row = rows[at];
  if (row === undefined) {
    return null;
  }

  switch (key) {
    case 'ArrowDown':
      return at + 1 < rows.length ? { kind: 'focus', index: at + 1 } : null;
    case 'ArrowUp':
      return at > 0 ? { kind: 'focus', index: at - 1 } : null;
    case 'Home':
      return at > 0 ? { kind: 'focus', index: 0 } : null;
    case 'End':
      return at < rows.length - 1 ? { kind: 'focus', index: rows.length - 1 } : null;
    case 'ArrowRight':
      if (!row.expandable) {
        return null;
      }
      return row.expanded ? { kind: 'focus', index: at + 1 } : { kind: 'open', id: row.node.id };
    case 'ArrowLeft': {
      if (row.expandable && row.expanded) {
        return { kind: 'close', id: row.node.id };
      }
      const parent = row.parentId === null ? -1 : rows.findIndex((candidate) => candidate.node.id === row.parentId);
      return parent >= 0 ? { kind: 'focus', index: parent } : null;
    }
    case '*': {
      const ids = rows.filter((candidate) => candidate.parentId === row.parentId && candidate.expandable && !candidate.expanded).map((candidate) => candidate.node.id);
      return ids.length > 0 ? { kind: 'open-siblings', ids } : null;
    }
    default:
      return null;
  }
}
