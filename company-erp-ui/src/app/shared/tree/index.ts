// The public surface of the shared library's "tree" group: the tree and the permission matrix (Stage 6). shared/public-api.ts re-exports this
// file as '@erp/ui'. The group's owner adds one export line per component.

export { Tree, TreeNodeCell, type TreeNodeContext } from './tree';
export type { TreeNode } from './tree-model';
export { PermissionTree, type PermissionTreeMode } from './permission-tree';

// What the matrix is given and what it says, and the rules of the cascade as plain functions (a screen uses them to tell whether the grants
// changed, to name a node by its path, and to warn of a grant the catalog no longer has).
export {
  ALL_ACTIONS,
  type EffectivePermission,
  type EffectiveSource,
  type PermissionCatalog,
  type PermissionCatalogAction,
  type PermissionCatalogNode,
  type PermissionGrant,
  type PermissionNodeType,
} from './permission-model';
export {
  PermissionIndex,
  coveredCodes,
  minimalGrants,
  sameGrants,
  toggleGrant,
  unknownGrants,
  type CatalogItem,
} from './permission-cascade';
