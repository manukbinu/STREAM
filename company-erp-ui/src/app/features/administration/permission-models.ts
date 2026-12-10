import type { PermissionGrant } from '@erp/ui';

// What the permission calls of the Administration API send and answer with (docs/adr/0020, Stage 6). The shapes of the catalog, a grant and an
// effective row are the library's, because the permission matrix takes them as they come.
export type { EffectivePermission, EffectiveSource, PermissionCatalog, PermissionCatalogAction, PermissionCatalogNode, PermissionGrant, PermissionNodeType } from '@erp/ui';

/** `GET roles/{id}/permissions` (and what `PUT` answers): what a role grants, and the version of the role it was read at. */
export interface RolePermissions {
  readonly version: number;
  /** A role the platform relies on: what it grants cannot be changed. */
  readonly system: boolean;
  readonly grants: readonly PermissionGrant[];
  /** The role grants more than the person asking holds: they may look at it and not change it (an administrator gives only what they hold). */
  readonly exceedsYours: boolean;
}

/** `PUT roles/{id}/permissions`: the grants replace the role's, in one step. */
export interface SaveRolePermissions {
  readonly version: number;
  readonly grants: readonly PermissionGrant[];
}

/** One person who holds a role (`GET roles/{id}/users`). */
export interface RolePerson {
  readonly id: number;
  readonly username: string;
  readonly displayName: string;
  readonly isActive: boolean;
}

/** A rule given to one person apart from their roles: it adds a permission (`grant`) or takes one away (`deny`). */
export type RuleEffect = 'grant' | 'deny';

export interface UserPermissionRule {
  readonly id: number;
  /** The node the rule is on (a page, or a menu, section or module, which covers everything under it). */
  readonly node: string;
  readonly action: string;
  readonly effect: RuleEffect;
  readonly reason: string | null;
}

/** `GET users/{id}/permissions`; adding and taking away a rule answer with the same, as the rules are now. */
export interface UserPermissions {
  readonly version: number;
  readonly rules: readonly UserPermissionRule[];
}

/** `POST users/{id}/permissions`: adds a rule, or replaces the one on the same node and action. A rule that takes something away needs a reason. */
export interface SaveUserRule {
  readonly node: string;
  readonly action: string;
  readonly effect: RuleEffect;
  readonly reason: string | null;
}
