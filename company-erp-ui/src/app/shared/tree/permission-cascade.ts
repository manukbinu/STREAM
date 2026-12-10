import { normalizeText } from '../overlays/internal/text';
import {
  ALL_ACTIONS,
  type EffectivePermission,
  type PermissionCatalog,
  type PermissionCatalogAction,
  type PermissionCatalogNode,
  type PermissionGrant,
} from './permission-model';

// The rules of the permission matrix, as plain functions of the catalog and the grants, so that they can be tested without a page.
//
// A grant is an action on a node. It COVERS that node and everything under it, pages that are added later included, and the action `all`
// covers every action. So a grant is redundant when something above it (or `all` on its own node) already covers it, and the list that
// is kept and sent is the MINIMAL one: no grant that another already covers. What is shown in a box follows from the same two ideas:
// a box is `granted` when the grant is on its own node, `covered` when a grant above it (or All actions on its row) reaches it.

/** A node of the catalog with its place in the tree. */
export interface CatalogItem {
  readonly node: PermissionCatalogNode;
  readonly code: string;
  /** 0 for a root. */
  readonly level: number;
  readonly parent: CatalogItem | null;
  readonly children: readonly CatalogItem[];
  /** The actions that can be granted on it, in the order of the matrix's columns (`all` first). */
  readonly actions: readonly string[];
}

interface BuildItem {
  readonly node: PermissionCatalogNode;
  readonly code: string;
  level: number;
  parent: BuildItem | null;
  readonly children: BuildItem[];
  actions: readonly string[];
}

/**
 * The catalog read as a tree: each node with its parent and children, in depth-first order, and the columns of the matrix. A node whose
 * parent the catalog does not hold is a root (the parent is switched off, or the person may not see it); a code that appears twice counts
 * once. It is built once for a catalog and then asked questions.
 */
export class PermissionIndex {
  /** Every node, a parent before its children, in the order of the catalog. */
  readonly items: readonly CatalogItem[];
  readonly roots: readonly CatalogItem[];
  /** The columns: `all` first, then every action that some node has, in the order the catalog lists the actions. */
  readonly columns: readonly PermissionCatalogAction[];

  private readonly byCode = new Map<string, CatalogItem>();

  constructor(catalog: PermissionCatalog) {
    const used = new Set<string>([ALL_ACTIONS]);
    for (const node of catalog.nodes) {
      node.actions.forEach((action) => used.add(action));
    }

    const named = new Map(catalog.actions.map((action) => [action.code, action] as const));
    const columns: PermissionCatalogAction[] = [named.get(ALL_ACTIONS) ?? { code: ALL_ACTIONS, name: ALL_ACTIONS }];
    for (const action of catalog.actions) {
      if (action.code !== ALL_ACTIONS && used.has(action.code) && !columns.some((column) => column.code === action.code)) {
        columns.push(action);
      }
    }
    // An action a node names and the catalog does not: still a column, called by its code.
    for (const code of used) {
      if (!columns.some((column) => column.code === code)) {
        columns.push({ code, name: code });
      }
    }
    this.columns = columns;

    const built = new Map<string, BuildItem>();
    for (const node of catalog.nodes) {
      if (!built.has(node.code)) {
        const has = new Set(node.actions);
        built.set(node.code, {
          node,
          code: node.code,
          level: 0,
          parent: null,
          children: [],
          actions: columns.filter((column) => column.code === ALL_ACTIONS || has.has(column.code)).map((column) => column.code),
        });
      }
    }

    const roots: BuildItem[] = [];
    for (const item of built.values()) {
      const parent = item.node.parentCode === null ? undefined : built.get(item.node.parentCode);
      if (parent === undefined || parent === item) {
        roots.push(item);
      } else {
        parent.children.push(item);
      }
    }

    const ordered: BuildItem[] = [];
    const visited = new Set<string>();
    const visit = (item: BuildItem, level: number, parent: BuildItem | null) => {
      // A node that is its own ancestor cannot be placed; the server does not send one, and a loop must not hang the screen.
      if (visited.has(item.code)) {
        return;
      }
      visited.add(item.code);
      item.level = level;
      item.parent = parent;
      ordered.push(item);
      item.children.forEach((child) => visit(child, level + 1, item));
    };
    roots.forEach((root) => visit(root, 0, null));

    this.items = ordered;
    this.roots = roots.filter((root) => visited.has(root.code));
    for (const item of ordered) {
      this.byCode.set(item.code, item);
    }
  }

  get(code: string): CatalogItem | undefined {
    return this.byCode.get(code);
  }

  /** Whether `action` can be granted on `node`: the node is in the catalog and has the action (`all` is on every node). */
  isValid(node: string, action: string): boolean {
    return this.byCode.get(node)?.actions.includes(action) ?? false;
  }

  /** The nodes above `item`, the root first. */
  ancestors(item: CatalogItem): readonly CatalogItem[] {
    const path: CatalogItem[] = [];
    for (let parent = item.parent; parent !== null; parent = parent.parent) {
      path.unshift(parent);
    }
    return path;
  }
}

/** What one box of the matrix is. */
export type CellMark =
  /** The action does not exist on this node: there is no box. */
  | { readonly kind: 'none' }
  /** Nothing grants it. */
  | { readonly kind: 'off' }
  /** A grant on this very node. */
  | { readonly kind: 'granted' }
  /** A grant above reaches it (or All actions on its own row does). `from` is the node that holds the grant and `action` what it grants there. */
  | { readonly kind: 'covered'; readonly from: string; readonly action: string };

const NONE: CellMark = { kind: 'none' };
const OFF: CellMark = { kind: 'off' };
const GRANTED: CellMark = { kind: 'granted' };

const keyOf = (node: string, action: string): string => `${node}\n${action}`;

/** The mark of every box: node code, then action code. Only the actions a node has are in its map. */
export type Marks = ReadonlyMap<string, ReadonlyMap<string, CellMark>>;

/** Which box is which, for these grants: the whole cascade, in one walk down the tree. */
export function marksOf(index: PermissionIndex, grants: readonly PermissionGrant[]): Marks {
  const held = new Set(grants.map((grant) => keyOf(grant.node, grant.action)));
  const marks = new Map<string, Map<string, CellMark>>();

  /** `above` says, for each action, the grant above that covers it (and for `all`, the grant above that covers everything). */
  const visit = (item: CatalogItem, above: ReadonlyMap<string, { readonly from: string; readonly action: string }>) => {
    const row = new Map<string, CellMark>();
    const everything = above.get(ALL_ACTIONS);
    const ownAll = held.has(keyOf(item.code, ALL_ACTIONS));

    for (const action of item.actions) {
      const reaching = action === ALL_ACTIONS ? everything : (above.get(action) ?? everything);
      if (reaching !== undefined) {
        row.set(action, { kind: 'covered', from: reaching.from, action: reaching.action });
      } else if (action !== ALL_ACTIONS && ownAll) {
        row.set(action, { kind: 'covered', from: item.code, action: ALL_ACTIONS });
      } else {
        row.set(action, held.has(keyOf(item.code, action)) ? GRANTED : OFF);
      }
    }
    marks.set(item.code, row);

    // What this node grants reaches everything under it. The grant nearest the top is the one that is named.
    let below = above;
    const own = item.actions.filter((action) => held.has(keyOf(item.code, action)));
    if (own.length > 0) {
      const next = new Map(above);
      for (const action of own) {
        if (!next.has(action)) {
          next.set(action, { from: item.code, action });
        }
      }
      below = next;
    }
    item.children.forEach((child) => visit(child, below));
  };

  index.roots.forEach((root) => visit(root, new Map()));
  return marks;
}

/** One box's mark, from `marksOf`. A node or an action the catalog does not have is `none`. */
export function markOf(marks: Marks, node: string, action: string): CellMark {
  return marks.get(node)?.get(action) ?? NONE;
}

/**
 * The smallest list of grants that covers what `grants` cover: no grant that something above it (or All actions on its node) already
 * covers, no duplicate, and nothing the catalog does not have. In the order of the matrix (the nodes as the menu is, `all` first), so the
 * same grants always make the same list.
 */
export function minimalGrants(index: PermissionIndex, grants: readonly PermissionGrant[]): readonly PermissionGrant[] {
  const marks = marksOf(index, grants);
  return index.items.flatMap((item) =>
    item.actions.filter((action) => markOf(marks, item.code, action).kind === 'granted').map((action): PermissionGrant => ({ node: item.code, action })),
  );
}

/** The grants that name a node the catalog does not have, or an action that node does not have: a matrix cannot show them. */
export function unknownGrants(index: PermissionIndex, grants: readonly PermissionGrant[]): readonly PermissionGrant[] {
  return grants.filter((grant) => !index.isValid(grant.node, grant.action));
}

/**
 * The grants after a box is ticked or unticked. Ticking adds the grant and drops what it now covers (the grants under it, and the actions
 * of its own row when it is All actions); unticking takes the grant off. A box that something above covers cannot be unticked, since the
 * grant that covers it is not on this node: the list comes back as it was.
 */
export function toggleGrant(index: PermissionIndex, grants: readonly PermissionGrant[], node: string, action: string, on: boolean): readonly PermissionGrant[] {
  const rest = grants.filter((grant) => !(grant.node === node && grant.action === action));
  return minimalGrants(index, on && index.isValid(node, action) ? [...rest, { node, action }] : rest);
}

/** Whether two lists grant exactly the same things, however they are ordered or repeated. */
export function sameGrants(a: readonly PermissionGrant[], b: readonly PermissionGrant[]): boolean {
  const left = new Set(a.map((grant) => keyOf(grant.node, grant.action)));
  const right = new Set(b.map((grant) => keyOf(grant.node, grant.action)));
  return left.size === right.size && [...left].every((key) => right.has(key));
}

/**
 * The permission codes (a page, a dot and an action: `administration.basic.companies.company.view`) that the grants cover. A grant on a module
 * covers every page under it, those added to the catalog later included, because it is read against the catalog as it is now.
 */
export function coveredCodes(index: PermissionIndex, grants: readonly PermissionGrant[]): ReadonlySet<string> {
  return codesOfMarks(index, marksOf(index, grants));
}

/** `coveredCodes` for marks that are already worked out. */
export function codesOfMarks(index: PermissionIndex, marks: Marks): ReadonlySet<string> {
  const codes = new Set<string>();
  for (const item of index.items) {
    if (item.node.type !== 'page') {
      continue;
    }
    for (const action of item.actions) {
      const mark = markOf(marks, item.code, action);
      if (action !== ALL_ACTIONS && (mark.kind === 'granted' || mark.kind === 'covered')) {
        codes.add(`${item.code}.${action}`);
      }
    }
  }
  return codes;
}

/** What a row says of itself: how many of its actions are granted (here or above), out of how many it has, and whether All actions is. */
export interface RowCounts {
  readonly granted: number;
  readonly total: number;
  readonly everything: boolean;
}

export function rowCounts(item: CatalogItem, marks: Marks): RowCounts {
  const row = marks.get(item.code);
  let granted = 0;
  let total = 0;
  for (const action of item.actions) {
    if (action === ALL_ACTIONS) {
      continue;
    }
    total++;
    const kind = row?.get(action)?.kind;
    if (kind === 'granted' || kind === 'covered') {
      granted++;
    }
  }
  const all = row?.get(ALL_ACTIONS)?.kind;
  return { granted, total, everything: all === 'granted' || all === 'covered' };
}

// --- the rows that are on screen ---------------------------------------------------------------------------------------------

/** A row of the matrix as it is drawn now. */
export interface VisibleRow {
  readonly item: CatalogItem;
  /** Whether it has rows under it that could be shown. */
  readonly expandable: boolean;
  /** Whether those rows are shown. */
  readonly expanded: boolean;
  /** Its place among the rows beside it that are shown, from 1, and how many there are. */
  readonly position: number;
  readonly siblings: number;
}

/**
 * The rows to draw. A node is shown when its parents are open; with a filter, the nodes whose name has what was typed in it (capitals and
 * accents do not count), the nodes above them, which are held open so that they can be seen, and the nodes under them, which are open or not
 * as they were.
 */
export function visibleRows(index: PermissionIndex, expanded: ReadonlySet<string>, filter: string): readonly VisibleRow[] {
  const needle = normalizeText(filter.trim());
  const filtering = needle !== '';

  const matches = new Set<string>();
  /** The node or something under it has a match: it is shown, and held open. */
  const reaches = new Set<string>();
  if (filtering) {
    for (const item of index.items) {
      if (normalizeText(item.node.name).includes(needle)) {
        matches.add(item.code);
      }
    }
    // Parents come before their children, so walking back up the list sees every child before its parent.
    for (let position = index.items.length - 1; position >= 0; position--) {
      const item = index.items[position];
      if (matches.has(item.code) || item.children.some((child) => reaches.has(child.code))) {
        reaches.add(item.code);
      }
    }
  }

  /** Under a match: shown whatever its own name is. */
  const underMatch = (item: CatalogItem): boolean => {
    for (let at: CatalogItem | null = item; at !== null; at = at.parent) {
      if (matches.has(at.code)) {
        return true;
      }
    }
    return false;
  };
  const shown = (item: CatalogItem): boolean => !filtering || reaches.has(item.code) || underMatch(item);

  const rows: VisibleRow[] = [];
  const walk = (items: readonly CatalogItem[]) => {
    const here = items.filter(shown);
    here.forEach((item, at) => {
      const below = item.children.filter(shown);
      // A node that has a match under it is held open; one that only is a match, or is under one, is open when it was opened.
      const open = below.length > 0 && (expanded.has(item.code) || (filtering && item.children.some((child) => reaches.has(child.code))));
      rows.push({ item, expandable: below.length > 0, expanded: open, position: at + 1, siblings: here.length });
      if (open) {
        walk(item.children);
      }
    });
  };
  walk(index.roots);
  return rows;
}

/**
 * The nodes that are open when nobody has opened or closed anything: the modules and sections, so that the menus can be seen, and whatever has
 * a grant in it, so that nothing that is granted is hidden.
 */
export function openByDefault(index: PermissionIndex, grants: readonly PermissionGrant[]): ReadonlySet<string> {
  const open = new Set<string>();
  for (const item of index.items) {
    if ((item.node.type === 'module' || item.node.type === 'section') && item.children.length > 0) {
      open.add(item.code);
    }
  }
  for (const grant of grants) {
    const item = index.get(grant.node);
    for (let parent = item?.parent ?? null; parent !== null; parent = parent.parent) {
      open.add(parent.code);
    }
  }
  return open;
}

/** Every node that has something under it: what is open when everything is. */
export function allBranches(index: PermissionIndex): ReadonlySet<string> {
  return new Set(index.items.filter((item) => item.children.length > 0).map((item) => item.code));
}

// --- the effective view ------------------------------------------------------------------------------------------------------

/** What the server said, by page and then action. */
export type EffectiveCells = ReadonlyMap<string, ReadonlyMap<string, EffectivePermission>>;

export function effectiveCells(rows: readonly EffectivePermission[]): EffectiveCells {
  const cells = new Map<string, Map<string, EffectivePermission>>();
  for (const row of rows) {
    const page = cells.get(row.page) ?? new Map<string, EffectivePermission>();
    page.set(row.action, row);
    cells.set(row.page, page);
  }
  return cells;
}

/** How many of the actions on a page, or on all the pages under a group, the person may do. */
export interface EffectiveCounts {
  readonly allowed: number;
  readonly total: number;
}

/** For every node: the actions its pages have (each page counts the actions it has once) and how many of them are allowed. */
export function effectiveCounts(index: PermissionIndex, cells: EffectiveCells): ReadonlyMap<string, EffectiveCounts> {
  const counts = new Map<string, EffectiveCounts>();
  for (let position = index.items.length - 1; position >= 0; position--) {
    const item = index.items[position];
    let allowed = 0;
    let total = 0;
    if (item.node.type === 'page') {
      for (const action of item.actions) {
        if (action !== ALL_ACTIONS) {
          total++;
          if (cells.get(item.code)?.get(action)?.allowed === true) {
            allowed++;
          }
        }
      }
    }
    for (const child of item.children) {
      const below = counts.get(child.code);
      allowed += below?.allowed ?? 0;
      total += below?.total ?? 0;
    }
    counts.set(item.code, { allowed, total });
  }
  return counts;
}

/**
 * What the server says decides an answer, with the nodes it names by code named as the matrix names them. A role is its name, and
 * `Accountant (on administration.basic)` when it grants through a node above the page; a rule given directly is the node it was written on and,
 * after a colon, the reason (`administration.basic.users: left the company`). A person reads `Accountant (on Basic)` and `User: left the company`.
 * What names no node of the catalog is left as it was written.
 */
export function describeVia(index: PermissionIndex, entry: string, direct: boolean): string {
  const nameOf = (code: string) => index.get(code.trim())?.node.name ?? code;
  if (direct) {
    const colon = entry.indexOf(': ');
    const head = colon === -1 ? entry : entry.slice(0, colon);
    return nameOf(head) + (colon === -1 ? '' : entry.slice(colon));
  }
  return entry.replace(/\(on ([^)]+)\)/g, (_match, code: string) => `(on ${nameOf(code)})`);
}

/** The permission codes a person may use, from the effective rows: what the summary counts. */
export function allowedCodes(rows: readonly EffectivePermission[]): ReadonlySet<string> {
  return new Set(rows.filter((row) => row.allowed && row.action !== ALL_ACTIONS).map((row) => `${row.page}.${row.action}`));
}
