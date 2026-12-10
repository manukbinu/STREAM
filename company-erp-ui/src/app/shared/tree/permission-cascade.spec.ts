import {
  COMPANY,
  ROLE,
  USER,
  YEAR,
  effective,
  permissionCatalog,
  withExtraPage,
} from '../../../testing/permissions';
import {
  PermissionIndex,
  allowedCodes,
  coveredCodes,
  describeVia,
  effectiveCells,
  effectiveCounts,
  markOf,
  marksOf,
  minimalGrants,
  openByDefault,
  rowCounts,
  sameGrants,
  toggleGrant,
  unknownGrants,
  visibleRows,
} from './permission-cascade';
import type { PermissionCatalog, PermissionGrant } from './permission-model';

const grant = (node: string, action: string): PermissionGrant => ({ node, action });
const index = (catalog: PermissionCatalog = permissionCatalog()) => new PermissionIndex(catalog);
const codes = (grants: readonly PermissionGrant[]) => grants.map((item) => `${item.node}:${item.action}`);

const BASIC = 'administration.basic';
const COMPANIES = 'administration.basic.companies';

describe('PermissionIndex', () => {
  it('lists the nodes depth first, a parent before the nodes under it, with their level', () => {
    const tree = index();

    expect(tree.items.slice(0, 5).map((item) => [item.code, item.level])).toEqual([
      ['administration', 0],
      ['administration.basic', 1],
      ['administration.basic.companies', 2],
      ['administration.basic.companies.company', 3],
      ['administration.basic.branches', 2],
    ]);
    expect(tree.roots.map((root) => root.code)).toEqual(['administration', 'settings']);
    // A module that has menus directly under it (Settings) is shallower than one with sections.
    expect(tree.get('settings.login-page.login-page')?.level).toBe(2);
  });

  it('makes the columns: All actions first, then each action some node has, in the order of the catalog', () => {
    const tree = index();

    expect(tree.columns.map((column) => column.code)).toEqual([
      'all',
      'view',
      'create',
      'edit',
      'delete',
      'restore',
      'export',
      'print',
      'open',
      'close',
      'lock',
      'reopen',
      'reopen-locked',
    ]);
  });

  it('gives a node the actions it has, All first, and a group the actions of the pages under it', () => {
    const tree = index();

    expect(tree.get(COMPANY)?.actions).toEqual(['all', 'view', 'create', 'edit', 'delete', 'restore', 'export', 'print']);
    expect(tree.get('administration.basic.users.access')?.actions).toEqual(['all', 'view', 'edit']);
    expect(tree.get(BASIC)?.actions).toContain('reopen-locked');
    expect(tree.isValid(COMPANY, 'reopen-locked')).toBe(false);
    expect(tree.isValid(YEAR, 'reopen-locked')).toBe(true);
    expect(tree.isValid('nowhere', 'view')).toBe(false);
  });

  it('puts the action `all` on every node even when the catalog does not name it', () => {
    const catalog: PermissionCatalog = {
      actions: [{ code: 'view', name: 'View' }],
      nodes: [{ code: 'a', name: 'A', type: 'page', parentCode: null, isActive: true, actions: ['view'] }],
    };

    expect(index(catalog).columns.map((column) => column.code)).toEqual(['all', 'view']);
    expect(index(catalog).get('a')?.actions).toEqual(['all', 'view']);
  });

  it('makes a node whose parent is not in the catalog a root, and counts a code that appears twice once', () => {
    const catalog: PermissionCatalog = {
      actions: [{ code: 'view', name: 'View' }],
      nodes: [
        { code: 'orphan', name: 'Orphan', type: 'menu', parentCode: 'gone', isActive: true, actions: ['view'] },
        { code: 'twin', name: 'First', type: 'page', parentCode: 'orphan', isActive: true, actions: ['view'] },
        { code: 'twin', name: 'Second', type: 'page', parentCode: 'orphan', isActive: true, actions: ['view'] },
      ],
    };
    const tree = index(catalog);

    expect(tree.roots.map((root) => root.code)).toEqual(['orphan']);
    expect(tree.items.map((item) => item.node.name)).toEqual(['Orphan', 'First']);
  });

  it('does not hang on nodes that are each other\'s parents', () => {
    const catalog: PermissionCatalog = {
      actions: [],
      nodes: [
        { code: 'a', name: 'A', type: 'menu', parentCode: 'b', isActive: true, actions: [] },
        { code: 'b', name: 'B', type: 'menu', parentCode: 'a', isActive: true, actions: [] },
        { code: 'c', name: 'C', type: 'menu', parentCode: 'c', isActive: true, actions: [] },
      ],
    };

    expect(index(catalog).items.map((item) => item.code)).toEqual(['c']);
  });

  it('names the nodes above one, the root first', () => {
    const tree = index();

    expect(tree.ancestors(tree.get(COMPANY)!).map((item) => item.code)).toEqual(['administration', BASIC, COMPANIES]);
    expect(tree.ancestors(tree.get('administration')!)).toEqual([]);
  });
});

describe('what a box is', () => {
  const tree = index();

  it('is off where nothing grants, and has no box where the action does not exist', () => {
    const marks = marksOf(tree, []);

    expect(markOf(marks, COMPANY, 'view')).toEqual({ kind: 'off' });
    expect(markOf(marks, COMPANY, 'reopen-locked')).toEqual({ kind: 'none' });
    expect(markOf(marks, 'nowhere', 'view')).toEqual({ kind: 'none' });
  });

  it('is granted on the node that has the grant', () => {
    const marks = marksOf(tree, [grant(COMPANY, 'edit')]);

    expect(markOf(marks, COMPANY, 'edit')).toEqual({ kind: 'granted' });
    expect(markOf(marks, COMPANY, 'view')).toEqual({ kind: 'off' });
  });

  it('is covered, and says by what, when a grant above reaches it: every level under it, whatever the page', () => {
    const marks = marksOf(tree, [grant('administration', 'view')]);

    expect(markOf(marks, 'administration', 'view')).toEqual({ kind: 'granted' });
    expect(markOf(marks, BASIC, 'view')).toEqual({ kind: 'covered', from: 'administration', action: 'view' });
    expect(markOf(marks, COMPANY, 'view')).toEqual({ kind: 'covered', from: 'administration', action: 'view' });
    expect(markOf(marks, YEAR, 'view')).toEqual({ kind: 'covered', from: 'administration', action: 'view' });
    // Only that action, and not another module.
    expect(markOf(marks, COMPANY, 'edit')).toEqual({ kind: 'off' });
    expect(markOf(marks, 'settings.login-page.login-page', 'view')).toEqual({ kind: 'off' });
  });

  it('is covered on its own row by All actions, and says it is that', () => {
    const marks = marksOf(tree, [grant(COMPANY, 'all')]);

    expect(markOf(marks, COMPANY, 'all')).toEqual({ kind: 'granted' });
    expect(markOf(marks, COMPANY, 'view')).toEqual({ kind: 'covered', from: COMPANY, action: 'all' });
    expect(markOf(marks, COMPANY, 'print')).toEqual({ kind: 'covered', from: COMPANY, action: 'all' });
    expect(markOf(marks, 'administration.basic.branches.branch', 'view')).toEqual({ kind: 'off' });
  });

  it('is covered under a node by All actions on it, All actions included', () => {
    const marks = marksOf(tree, [grant(COMPANIES, 'all')]);

    expect(markOf(marks, COMPANIES, 'edit')).toEqual({ kind: 'covered', from: COMPANIES, action: 'all' });
    expect(markOf(marks, COMPANY, 'all')).toEqual({ kind: 'covered', from: COMPANIES, action: 'all' });
    expect(markOf(marks, COMPANY, 'delete')).toEqual({ kind: 'covered', from: COMPANIES, action: 'all' });
  });

  it('names the grant nearest the top when two reach a box (a list that was not minimal)', () => {
    const marks = marksOf(tree, [grant(COMPANIES, 'view'), grant(BASIC, 'view')]);

    expect(markOf(marks, COMPANY, 'view')).toEqual({ kind: 'covered', from: BASIC, action: 'view' });
    // The grant that something above covers is covered itself: it is not a grant to untick.
    expect(markOf(marks, COMPANIES, 'view')).toEqual({ kind: 'covered', from: BASIC, action: 'view' });
  });

  it('ignores a grant that names an action the node does not have', () => {
    const marks = marksOf(tree, [grant(COMPANY, 'reopen-locked')]);

    expect(markOf(marks, COMPANY, 'reopen-locked')).toEqual({ kind: 'none' });
    expect(markOf(marks, YEAR, 'reopen-locked')).toEqual({ kind: 'off' });
  });
});

describe('the minimal list of grants', () => {
  const tree = index();

  it('drops a grant that one above it covers, keeping the one above', () => {
    const grants = [grant(COMPANY, 'view'), grant(COMPANIES, 'view'), grant(COMPANY, 'edit')];

    expect(codes(minimalGrants(tree, grants))).toEqual([`${COMPANIES}:view`, `${COMPANY}:edit`]);
  });

  it('drops the actions of a row when All actions is on that row, and everything under a node that has All actions', () => {
    const grants = [grant(COMPANY, 'view'), grant(COMPANY, 'all'), grant(COMPANIES, 'all'), grant(COMPANY, 'edit')];

    expect(codes(minimalGrants(tree, grants))).toEqual([`${COMPANIES}:all`]);
  });

  it('keeps a grant on another branch of the tree', () => {
    const grants = [grant(COMPANIES, 'all'), grant('administration.basic.branches.branch', 'view')];

    expect(codes(minimalGrants(tree, grants))).toEqual([`${COMPANIES}:all`, 'administration.basic.branches.branch:view']);
  });

  it('counts a grant twice once, and leaves out what the catalog does not have', () => {
    const grants = [grant(COMPANY, 'view'), grant(COMPANY, 'view'), grant('gone', 'view'), grant(COMPANY, 'reopen-locked')];

    expect(codes(minimalGrants(tree, grants))).toEqual([`${COMPANY}:view`]);
    expect(codes(unknownGrants(tree, grants))).toEqual(['gone:view', `${COMPANY}:reopen-locked`]);
  });

  it('is in the order of the matrix whatever order it was given in, and gives the same list when asked again', () => {
    const grants = [grant(ROLE, 'view'), grant(COMPANY, 'edit'), grant(COMPANY, 'all'), grant('settings.login-page.login-page', 'view')];
    const once = minimalGrants(tree, grants);

    expect(codes(once)).toEqual([`${COMPANY}:all`, `${ROLE}:view`, 'settings.login-page.login-page:view']);
    expect(minimalGrants(tree, once)).toEqual(once);
    expect(minimalGrants(tree, [...grants].reverse())).toEqual(once);
  });

  it('is empty for no grants', () => {
    expect(minimalGrants(tree, [])).toEqual([]);
  });
});

describe('ticking and unticking', () => {
  const tree = index();

  it('adds a grant', () => {
    expect(codes(toggleGrant(tree, [], COMPANY, 'view', true))).toEqual([`${COMPANY}:view`]);
  });

  it('removes the grants under a node that is ticked, because it covers them', () => {
    const before = [grant(COMPANY, 'view'), grant('administration.basic.branches.branch', 'view'), grant(COMPANY, 'edit')];

    expect(codes(toggleGrant(tree, before, BASIC, 'view', true))).toEqual([`${BASIC}:view`, `${COMPANY}:edit`]);
  });

  it('removes everything a row has, and under it, when All actions is ticked', () => {
    const before = [grant(COMPANY, 'view'), grant(COMPANY, 'edit'), grant(ROLE, 'view')];

    expect(codes(toggleGrant(tree, before, COMPANY, 'all', true))).toEqual([`${COMPANY}:all`, `${ROLE}:view`]);
  });

  it('takes a grant off when it is unticked, and nothing else', () => {
    const before = [grant(COMPANY, 'view'), grant(COMPANY, 'edit')];

    expect(codes(toggleGrant(tree, before, COMPANY, 'view', false))).toEqual([`${COMPANY}:edit`]);
  });

  it('does nothing when a box that something above covers is ticked: the grant would be redundant', () => {
    const before = [grant(BASIC, 'view')];

    expect(toggleGrant(tree, before, COMPANY, 'view', true)).toEqual(before);
  });

  it('cannot untick a box that something above covers: the grant that covers it is not on its node', () => {
    const before = [grant(BASIC, 'view')];

    expect(toggleGrant(tree, before, COMPANY, 'view', false)).toEqual(before);
  });

  it('unticking the ancestor gives back what was under it, which is not granted any more', () => {
    const before = [grant(BASIC, 'view')];
    const after = toggleGrant(tree, before, BASIC, 'view', false);

    expect(after).toEqual([]);
    expect(markOf(marksOf(tree, after), COMPANY, 'view')).toEqual({ kind: 'off' });
  });

  it('refuses an action the node does not have', () => {
    expect(toggleGrant(tree, [], COMPANY, 'reopen-locked', true)).toEqual([]);
  });

  it('does not change the list it was given', () => {
    const before = Object.freeze([grant(COMPANY, 'view')]);

    expect(() => toggleGrant(tree, before, COMPANY, 'edit', true)).not.toThrow();
    expect(before).toHaveLength(1);
  });
});

describe('the permissions the grants cover', () => {
  it('is every page and action under a grant on a module', () => {
    const tree = index();
    const covered = coveredCodes(tree, [grant('settings', 'view')]);

    expect([...covered]).toEqual(['settings.login-page.login-page.view', 'settings.organization-defaults.organization-defaults.view']);
  });

  it('is every action of a page for All actions on the page, and not the others', () => {
    const covered = coveredCodes(index(), [grant('administration.basic.users.access', 'all')]);

    expect([...covered]).toEqual(['administration.basic.users.access.view', 'administration.basic.users.access.edit']);
  });

  it('covers a page added to the catalog later, without a new grant', () => {
    const grants = [grant('administration', 'all')];
    const before = coveredCodes(index(), grants);
    const grown = withExtraPage(permissionCatalog(), 'administration.basic.companies', 'administration.basic.companies.contact', 'Contact', ['view', 'edit']);
    const after = coveredCodes(index(grown), grants);

    expect(before.has('administration.basic.companies.contact.view')).toBe(false);
    expect(after.has('administration.basic.companies.contact.view')).toBe(true);
    expect(after.has('administration.basic.companies.contact.edit')).toBe(true);
    expect(after.size).toBe(before.size + 2);
  });

  it('counts an action once however many grants reach it, and none for nothing', () => {
    const tree = index();

    expect(coveredCodes(tree, []).size).toBe(0);
    expect(coveredCodes(tree, [grant('administration', 'view'), grant(COMPANY, 'view')]).size).toBe(coveredCodes(tree, [grant('administration', 'view')]).size);
  });

  it('is every permission of the platform for All actions on both modules', () => {
    const tree = index();
    const everything = coveredCodes(tree, [grant('administration', 'all'), grant('settings', 'all')]);
    const pages = tree.items.filter((item) => item.node.type === 'page');

    expect(everything.size).toBe(pages.reduce((total, page) => total + page.actions.length - 1, 0));
  });
});

describe('what a row says of itself', () => {
  const tree = index();

  it('counts the actions that are granted here or above, out of the actions it has', () => {
    const marks = marksOf(tree, [grant(COMPANY, 'view'), grant(COMPANY, 'edit')]);

    expect(rowCounts(tree.get(COMPANY)!, marks)).toEqual({ granted: 2, total: 7, everything: false });
    expect(rowCounts(tree.get(ROLE)!, marks)).toEqual({ granted: 0, total: 7, everything: false });
  });

  it('counts every action of a row that All actions is on, and of a row under a grant above', () => {
    const marks = marksOf(tree, [grant(COMPANY, 'all'), grant('administration.basic.roles', 'view')]);

    expect(rowCounts(tree.get(COMPANY)!, marks)).toEqual({ granted: 7, total: 7, everything: true });
    expect(rowCounts(tree.get(ROLE)!, marks)).toEqual({ granted: 1, total: 7, everything: false });
  });
});

describe('the rows that are on screen', () => {
  const tree = index();
  const names = (rows: ReturnType<typeof visibleRows>) => rows.map((row) => row.item.node.name);

  it('shows the modules alone when nothing is open', () => {
    const rows = visibleRows(tree, new Set(), '');

    expect(names(rows)).toEqual(['Administration', 'Settings']);
    expect(rows.every((row) => row.expandable && !row.expanded)).toBe(true);
  });

  it('shows what is under a node that is open, and says where each row is among the ones beside it', () => {
    const rows = visibleRows(tree, new Set(['administration', BASIC]), '');

    expect(names(rows)).toEqual(['Administration', 'Basic', 'Company', 'Branch', 'User', 'Role', 'Financial Management', 'Activity', 'Settings']);
    expect(rows.find((row) => row.item.code === 'administration.basic.branches')).toMatchObject({ position: 2, siblings: 5, expandable: true, expanded: false });
    expect(rows.find((row) => row.item.code === BASIC)).toMatchObject({ position: 1, siblings: 2, expanded: true });
  });

  it('does not show what is under a node that is open if a node above it is closed', () => {
    const rows = visibleRows(tree, new Set([COMPANIES]), '');

    expect(names(rows)).toEqual(['Administration', 'Settings']);
  });

  it('has no rows under a page, which has none to show', () => {
    const rows = visibleRows(tree, new Set(['administration', BASIC, COMPANIES]), '');
    const page = rows.find((row) => row.item.code === COMPANY)!;

    expect(page).toMatchObject({ expandable: false, expanded: false });
  });

  it('shows with a filter the nodes whose name has what was typed, and holds open the nodes above them', () => {
    const rows = visibleRows(tree, new Set(), 'permissions');

    expect(names(rows)).toEqual(['Administration', 'Basic', 'Role', 'Role permissions']);
    expect(rows.filter((row) => row.expandable).every((row) => row.expanded || row.item.code === 'administration.basic.roles.permissions')).toBe(true);
    expect(rows.find((row) => row.item.code === 'administration.basic.roles')).toMatchObject({ expanded: true });
  });

  it('shows what is under a node that matches, as they were left', () => {
    // "management" is the name of the menu and of nothing under it.
    const closed = visibleRows(tree, new Set(), 'management');
    const open = visibleRows(tree, new Set(['administration.basic.financial-management']), 'management');

    expect(names(closed)).toEqual(['Administration', 'Basic', 'Financial Management']);
    expect(names(open)).toEqual(['Administration', 'Basic', 'Financial Management', 'Financial Year', 'Financial Period']);
  });

  it('ignores capitals, accents and the spaces round what was typed', () => {
    const catalog: PermissionCatalog = {
      actions: [{ code: 'view', name: 'View' }],
      nodes: [
        { code: 'm', name: 'Zürich office', type: 'menu', parentCode: null, isActive: true, actions: ['view'] },
        { code: 'n', name: 'Berlin', type: 'menu', parentCode: null, isActive: true, actions: ['view'] },
      ],
    };

    expect(names(visibleRows(index(catalog), new Set(), '  ZURICH '))).toEqual(['Zürich office']);
  });

  it('shows nothing when nothing matches', () => {
    expect(visibleRows(tree, new Set(['administration']), 'zzz')).toEqual([]);
  });

  it('opens the modules and sections by default, and what has a grant in it', () => {
    expect([...openByDefault(tree, [])].sort()).toEqual(['administration', 'administration.activity', BASIC, 'settings'].sort());
    expect(openByDefault(tree, [grant(COMPANY, 'view')]).has(COMPANIES)).toBe(true);
    expect(openByDefault(tree, []).has(COMPANIES)).toBe(false);
  });
});

describe('the same grants', () => {
  it('are the same however they are ordered or repeated', () => {
    expect(sameGrants([grant('a', 'view'), grant('b', 'edit')], [grant('b', 'edit'), grant('a', 'view'), grant('a', 'view')])).toBe(true);
    expect(sameGrants([grant('a', 'view')], [grant('a', 'edit')])).toBe(false);
    expect(sameGrants([], [grant('a', 'view')])).toBe(false);
    expect(sameGrants([], [])).toBe(true);
  });
});

describe('the effective view', () => {
  const tree = index();
  const rows = [
    effective(COMPANY, 'view', 'role', ['Accountant']),
    effective(COMPANY, 'edit', 'direct-grant', [`${COMPANIES}: Month end`]),
    effective(COMPANY, 'delete', 'direct-deny', [`${BASIC}: Left the finance team`]),
    effective(COMPANY, 'create', 'none'),
    effective(ROLE, 'view', 'role', ['Accountant']),
  ];

  it('finds a row by page and action', () => {
    const cells = effectiveCells(rows);

    expect(cells.get(COMPANY)?.get('edit')?.source).toBe('direct-grant');
    expect(cells.get(COMPANY)?.get('restore')).toBeUndefined();
    expect(cells.get('nowhere')).toBeUndefined();
  });

  it('counts, for a page, the actions it has and those that are allowed, and for a group those of its pages together', () => {
    const counts = effectiveCounts(tree, effectiveCells(rows));

    expect(counts.get(COMPANY)).toEqual({ allowed: 2, total: 7 });
    expect(counts.get(ROLE)).toEqual({ allowed: 1, total: 7 });
    expect(counts.get(COMPANIES)).toEqual({ allowed: 2, total: 7 });
    expect(counts.get(BASIC)?.allowed).toBe(3);
    expect(counts.get('administration')?.allowed).toBe(3);
    expect(counts.get('settings')).toEqual({ allowed: 0, total: 4 });
  });

  it('lists the permission codes that are allowed', () => {
    expect([...allowedCodes(rows)]).toEqual([`${COMPANY}.view`, `${COMPANY}.edit`, `${ROLE}.view`]);
    expect(USER).toBeTruthy();
  });
});

describe('what decides an answer, in words', () => {
  const tree = index();

  it('leaves a role as it is, and names the node it grants through', () => {
    expect(describeVia(tree, 'Accountant', false)).toBe('Accountant');
    expect(describeVia(tree, 'Accountant (on administration.basic)', false)).toBe('Accountant (on Basic)');
    expect(describeVia(tree, 'Accountant (on administration.basic.companies.company)', false)).toBe('Accountant (on Company)');
  });

  it('leaves what names no node of the catalog as it was written', () => {
    expect(describeVia(tree, 'Accountant (on somewhere.else)', false)).toBe('Accountant (on somewhere.else)');
    expect(describeVia(tree, 'Accountant (on A) and Auditor (on B)', false)).toBe('Accountant (on A) and Auditor (on B)');
  });

  it('names the node a rule was written on, and keeps its reason as it was given, colons and all', () => {
    expect(describeVia(tree, 'administration.basic.users', true)).toBe('User');
    expect(describeVia(tree, 'administration.basic.users: left the company', true)).toBe('User: left the company');
    expect(describeVia(tree, 'administration: moved: to another team', true)).toBe('Administration: moved: to another team');
  });

  it('leaves a rule that names no node as it was written', () => {
    expect(describeVia(tree, 'left the company', true)).toBe('left the company');
    expect(describeVia(tree, '', true)).toBe('');
  });
});
