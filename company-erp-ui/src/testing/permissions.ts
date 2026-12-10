import type { EffectivePermission, PermissionCatalog, PermissionCatalogAction, PermissionCatalogNode, PermissionNodeType } from '../app/shared/tree/permission-model';

/** A permission catalog as the API sends it, for specs: the shape and the codes of the platform's own Administration and Settings modules. */

const ACTIONS: readonly PermissionCatalogAction[] = [
  { code: 'all', name: 'All' },
  { code: 'view', name: 'View' },
  { code: 'create', name: 'Create' },
  { code: 'edit', name: 'Edit' },
  { code: 'delete', name: 'Delete' },
  { code: 'restore', name: 'Restore' },
  { code: 'approve', name: 'Approve' },
  { code: 'reject', name: 'Reject' },
  { code: 'export', name: 'Export' },
  { code: 'print', name: 'Print' },
  { code: 'import', name: 'Import' },
  { code: 'open', name: 'Open' },
  { code: 'close', name: 'Close' },
  { code: 'lock', name: 'Lock' },
  { code: 'reopen', name: 'Reopen' },
  { code: 'reopen-locked', name: 'Reopen locked' },
];

export const RECORD_ACTIONS: readonly string[] = ['view', 'create', 'edit', 'delete', 'restore', 'export', 'print'];
export const LIFECYCLE_ACTIONS: readonly string[] = ['view', 'create', 'edit', 'delete', 'restore', 'open', 'close', 'lock', 'reopen', 'reopen-locked'];
export const SETTINGS_ACTIONS: readonly string[] = ['view', 'edit'];

interface Spec {
  readonly code: string;
  readonly name: string;
  readonly type: PermissionNodeType;
  readonly actions?: readonly string[];
  readonly children?: readonly Spec[];
  readonly isActive?: boolean;
}

const page = (code: string, name: string, actions: readonly string[]): Spec => ({ code, name, type: 'page', actions });
const group = (type: Exclude<PermissionNodeType, 'page'>, code: string, name: string, ...children: Spec[]): Spec => ({ code, name, type, children });

/** The nodes in the order of the menu; a group has the actions of the pages under it. */
function flatten(spec: Spec, parentCode: string | null, into: PermissionCatalogNode[]): readonly string[] {
  const at = into.length;
  into.push({ code: spec.code, name: spec.name, type: spec.type, parentCode, isActive: spec.isActive ?? true, actions: [] });
  const below = new Set<string>(spec.actions ?? []);
  for (const child of spec.children ?? []) {
    flatten(child, spec.code, into).forEach((action) => below.add(action));
  }
  const ordered = ACTIONS.map((action) => action.code).filter((code) => code === 'all' || below.has(code));
  into[at] = { ...into[at], actions: ordered };
  return ordered;
}

/** Administration (the basic section with the five menus, and the activity log) and Settings. */
export const CATALOG_SPECS: readonly Spec[] = [
  group(
    'module',
    'administration',
    'Administration',
    group(
      'section',
      'administration.basic',
      'Basic',
      group('menu', 'administration.basic.companies', 'Company', page('administration.basic.companies.company', 'Company', RECORD_ACTIONS)),
      group('menu', 'administration.basic.branches', 'Branch', page('administration.basic.branches.branch', 'Branch', RECORD_ACTIONS)),
      group(
        'menu',
        'administration.basic.users',
        'User',
        page('administration.basic.users.user', 'User', RECORD_ACTIONS),
        page('administration.basic.users.access', 'User access', SETTINGS_ACTIONS),
      ),
      group(
        'menu',
        'administration.basic.roles',
        'Role',
        page('administration.basic.roles.role', 'Role', RECORD_ACTIONS),
        page('administration.basic.roles.permissions', 'Role permissions', SETTINGS_ACTIONS),
      ),
      group(
        'menu',
        'administration.basic.financial-management',
        'Financial Management',
        page('administration.basic.financial-management.financial-year', 'Financial Year', LIFECYCLE_ACTIONS),
        page('administration.basic.financial-management.financial-period', 'Financial Period', LIFECYCLE_ACTIONS),
      ),
    ),
    group(
      'section',
      'administration.activity',
      'Activity',
      group('menu', 'administration.activity.activity-logs', 'Activity Log', page('administration.activity.activity-logs.activity-log', 'Activity Log', ['view', 'export', 'print'])),
      group('menu', 'administration.activity.deleted-records', 'Deleted Records', page('administration.activity.deleted-records.deleted-record', 'Deleted records', ['view'])),
    ),
  ),
  group(
    'module',
    'settings',
    'Settings',
    group('menu', 'settings.login-page', 'Login Page', page('settings.login-page.login-page', 'Login Page', SETTINGS_ACTIONS)),
    group('menu', 'settings.organization-defaults', 'Organization Defaults', page('settings.organization-defaults.organization-defaults', 'Organization Defaults', SETTINGS_ACTIONS)),
  ),
];

/** The catalog of `CATALOG_SPECS`, as `GET /api/v1/administration/permissions/catalog` answers it. */
export function permissionCatalog(): PermissionCatalog {
  const nodes: PermissionCatalogNode[] = [];
  CATALOG_SPECS.forEach((spec) => flatten(spec, null, nodes));
  return { actions: ACTIONS, nodes };
}

/** A catalog with one more page under an existing menu: what a module that grows looks like. */
export function withExtraPage(catalog: PermissionCatalog, parentCode: string, code: string, name: string, actions: readonly string[]): PermissionCatalog {
  const added: PermissionCatalogNode = { code, name, type: 'page', parentCode, isActive: true, actions: ['all', ...actions] };
  const at = catalog.nodes.findIndex((node) => node.parentCode === parentCode);
  const nodes = [...catalog.nodes];
  nodes.splice(at === -1 ? nodes.length : at, 0, added);
  return { ...catalog, nodes };
}

export const COMPANY = 'administration.basic.companies.company';
export const USER = 'administration.basic.users.user';
export const ROLE = 'administration.basic.roles.role';
export const YEAR = 'administration.basic.financial-management.financial-year';

/** An effective row. */
export const effective = (page: string, action: string, source: EffectivePermission['source'], via: readonly string[] = []): EffectivePermission => ({
  page,
  action,
  allowed: source === 'role' || source === 'direct-grant',
  source,
  via,
});
