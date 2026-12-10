import type { EffectivePermission, EffectiveSource, PermissionCatalog, PermissionCatalogNode, PermissionNodeType, TreeNode } from '@erp/ui';

// What the tree cards of the UI kit show: made-up departments, and a permission catalog shaped like the platform's own (Administration with
// its basic and activity sections, Settings), with the same codes, so that what is on the page is what a role editor will show.

export const DEPARTMENTS: readonly TreeNode[] = [
  {
    id: 'company',
    label: 'Northwind Traders',
    icon: 'building',
    children: [
      {
        id: 'finance',
        label: 'Finance',
        children: [
          { id: 'payables', label: 'Payables' },
          { id: 'receivables', label: 'Receivables' },
          { id: 'treasury', label: 'Treasury', disabled: true },
        ],
      },
      { id: 'procurement', label: 'Procurement', children: [{ id: 'sourcing', label: 'Sourcing' }, { id: 'purchasing', label: 'Purchasing' }] },
      { id: 'people', label: 'People and culture' },
    ],
  },
  {
    id: 'branches',
    label: 'Branches',
    icon: 'map-pin',
    children: [
      { id: 'dubai', label: 'Dubai head office' },
      { id: 'lagos', label: 'Lagos' },
      { id: 'pune', label: 'Pune' },
    ],
  },
  { id: 'archive', label: 'Archive', icon: 'inbox' },
];

export const LONG_LABELS: readonly TreeNode[] = [
  {
    id: 'long',
    label: 'Legal, regulatory and compliance matters, including every contract that was signed before the company moved its registered office',
    children: [{ id: 'long-a', label: 'Supercalifragilisticexpialidocious-department-with-no-spaces-in-its-name-at-all-to-see-where-it-breaks' }],
  },
  { id: 'short', label: 'Short' },
];

const ACTIONS = [
  { code: 'all', name: 'All' },
  { code: 'view', name: 'View' },
  { code: 'create', name: 'Create' },
  { code: 'edit', name: 'Edit' },
  { code: 'delete', name: 'Delete' },
  { code: 'restore', name: 'Restore' },
  { code: 'approve', name: 'Approve' },
  { code: 'export', name: 'Export' },
  { code: 'print', name: 'Print' },
  { code: 'open', name: 'Open' },
  { code: 'close', name: 'Close' },
  { code: 'lock', name: 'Lock' },
  { code: 'reopen', name: 'Reopen' },
  { code: 'reopen-locked', name: 'Reopen locked' },
] as const;

const RECORDS = ['view', 'create', 'edit', 'delete', 'restore', 'export', 'print'];
const LIFE_CYCLE = ['view', 'create', 'edit', 'delete', 'restore', 'open', 'close', 'lock', 'reopen', 'reopen-locked'];
const SETTINGS = ['view', 'edit'];

interface Spec {
  readonly code: string;
  readonly name: string;
  readonly type: PermissionNodeType;
  readonly actions?: readonly string[];
  readonly children?: readonly Spec[];
}

const page = (code: string, name: string, actions: readonly string[]): Spec => ({ code, name, type: 'page', actions });
const group = (type: Exclude<PermissionNodeType, 'page'>, code: string, name: string, ...children: Spec[]): Spec => ({ code, name, type, children });

const SPECS: readonly Spec[] = [
  group(
    'module',
    'administration',
    'Administration',
    group(
      'section',
      'administration.basic',
      'Basic',
      group('menu', 'administration.basic.companies', 'Company', page('administration.basic.companies.company', 'Company', RECORDS)),
      group('menu', 'administration.basic.branches', 'Branch', page('administration.basic.branches.branch', 'Branch', RECORDS)),
      group('menu', 'administration.basic.users', 'User', page('administration.basic.users.user', 'User', RECORDS), page('administration.basic.users.access', 'User access', SETTINGS)),
      group('menu', 'administration.basic.roles', 'Role', page('administration.basic.roles.role', 'Role', RECORDS), page('administration.basic.roles.permissions', 'Role permissions', SETTINGS)),
      group(
        'menu',
        'administration.basic.financial-management',
        'Financial Management',
        page('administration.basic.financial-management.financial-year', 'Financial Year', LIFE_CYCLE),
        page('administration.basic.financial-management.financial-period', 'Financial Period', LIFE_CYCLE),
      ),
    ),
    group('section', 'administration.activity', 'Activity', group('menu', 'administration.activity.activity-logs', 'Activity Log', page('administration.activity.activity-logs.activity-log', 'Activity Log', ['view', 'export', 'print']))),
  ),
  group(
    'module',
    'settings',
    'Settings',
    group('menu', 'settings.login-page', 'Login Page', page('settings.login-page.login-page', 'Login Page', SETTINGS)),
    group('menu', 'settings.organization-defaults', 'Organization Defaults', page('settings.organization-defaults.organization-defaults', 'Organization Defaults', SETTINGS)),
  ),
];

function flatten(spec: Spec, parentCode: string | null, into: PermissionCatalogNode[], isActive = true): readonly string[] {
  const at = into.length;
  into.push({ code: spec.code, name: spec.name, type: spec.type, parentCode, isActive, actions: [] });
  const below = new Set<string>(spec.actions ?? []);
  for (const child of spec.children ?? []) {
    flatten(child, spec.code, into, isActive).forEach((action) => below.add(action));
  }
  const ordered = ACTIONS.map((action) => action.code).filter((code) => code === 'all' || below.has(code));
  into[at] = { ...into[at], actions: ordered };
  return ordered;
}

/** The catalog as `GET permissions/catalog` answers it. */
export function sampleCatalog(): PermissionCatalog {
  const nodes: PermissionCatalogNode[] = [];
  SPECS.forEach((spec) => flatten(spec, null, nodes));
  return { actions: ACTIONS, nodes };
}

/** The same, with one menu switched off and a page whose name is far too long, for the states that are not the usual one. */
export function awkwardCatalog(): PermissionCatalog {
  const catalog = sampleCatalog();
  return {
    ...catalog,
    nodes: catalog.nodes.map((node) => {
      if (node.code === 'administration.basic.branches' || node.code === 'administration.basic.branches.branch') {
        return { ...node, isActive: false };
      }
      return node.code === 'administration.basic.roles.permissions'
        ? { ...node, name: 'Permissions of a role, including the ones that only an administrator who holds every one of them may give to somebody else' }
        : node;
    }),
  };
}

const COMPANY = 'administration.basic.companies.company';

/** What a person who holds the Accountant and Auditor roles, and has been given and refused a few things directly, may do. */
export function sampleEffective(catalog: PermissionCatalog): readonly EffectivePermission[] {
  const rows: EffectivePermission[] = [];
  for (const node of catalog.nodes) {
    if (node.type !== 'page') {
      continue;
    }
    for (const action of node.actions) {
      if (action === 'all') {
        continue;
      }
      let source: EffectiveSource = 'none';
      let via: readonly string[] = [];
      // `via` is written as the server writes it: a role by its name (and the node it grants through, when that is above the page), a rule given
      // directly by the node it was written on and its reason.
      if (node.code === COMPANY && action === 'delete') {
        [source, via] = ['direct-deny', [`${COMPANY}: Left the finance team`]];
      } else if (node.code === COMPANY && action === 'edit') {
        [source, via] = ['direct-grant', [`${COMPANY}: Month-end close`]];
      } else if (node.code.startsWith('administration.basic.financial-management') && action !== 'reopen-locked' && action !== 'delete' && action !== 'restore') {
        [source, via] = ['role', ['Accountant (on administration.basic.financial-management)']];
      } else if (action === 'view') {
        [source, via] = ['role', ['Accountant', 'Auditor']];
      } else if (action === 'export' || action === 'print') {
        [source, via] = ['role', ['Auditor (on administration)']];
      }
      rows.push({ page: node.code, action, allowed: source === 'role' || source === 'direct-grant', source, via });
    }
  }
  return rows;
}
