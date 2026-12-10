/**
 * What the permission matrix is given, in the shape the API has (`GET /api/v1/administration/permissions/catalog` and the grants and
 * effective rows that go with it). The library defines the shapes and the application's own models are these types, so a screen hands the
 * answer of the server to the matrix as it is.
 */

/** The action that grants every other one: on a node, everything on it and under it, including actions and pages added later. */
export const ALL_ACTIONS = 'all';

/** What a node of the catalog is: a module holds sections (or menus), a section menus, a menu pages. The permissions are on pages. */
export type PermissionNodeType = 'module' | 'section' | 'menu' | 'page';

/** One verb: `view`, `create`, `reopen-locked`. Its `name` is what a column is called. */
export interface PermissionCatalogAction {
  readonly code: string;
  readonly name: string;
}

/** One row of the matrix. `actions` are the verbs that exist on it: on a page its own, on a group those of the pages under it. */
export interface PermissionCatalogNode {
  readonly code: string;
  readonly name: string;
  readonly type: PermissionNodeType;
  /** The node above it; `null` for a module. A parent the catalog does not hold makes the node a root. */
  readonly parentCode: string | null;
  readonly isActive: boolean;
  readonly actions: readonly string[];
}

/** The tree of everything a permission can be given on, ordered as the menu is. */
export interface PermissionCatalog {
  readonly actions: readonly PermissionCatalogAction[];
  readonly nodes: readonly PermissionCatalogNode[];
}

/**
 * One thing a role grants: an action on a node. A grant covers the node, everything under it (pages added later too), and, when the action is
 * `all`, every action on them.
 */
export interface PermissionGrant {
  readonly node: string;
  readonly action: string;
}

/** Where an answer of the effective view comes from. */
export type EffectiveSource = 'role' | 'direct-grant' | 'direct-deny' | 'none';

/** What a person may do with one action on one page, and what decides it. `via` names the roles, or the rule and its reason. */
export interface EffectivePermission {
  readonly page: string;
  readonly action: string;
  readonly allowed: boolean;
  readonly source: EffectiveSource;
  readonly via: readonly string[];
}
