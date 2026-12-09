import type { NavigationNode } from '@erp/core';
import { LOGOUT_NODE, toNavNodes } from './nav-nodes';

const node = (code: string, kind: NavigationNode['kind'], items: NavigationNode[] = [], route: string | null = null): NavigationNode => ({
  code,
  name: code.toUpperCase(),
  kind,
  icon: 'building',
  route,
  items,
});

describe('toNavNodes', () => {
  it('has nothing but Logout when the person may see nothing', () => {
    expect(toNavNodes([])).toEqual([LOGOUT_NODE]);
  });

  it('keeps the server\'s order and ends with Logout, whatever the menu holds', () => {
    const nodes = toNavNodes([node('a', 'module'), node('settings', 'module')]);

    expect(nodes.map((entry) => entry.id)).toEqual(['a', 'settings', 'logout']);
    expect(nodes.at(-1)).toEqual({ id: 'logout', label: 'Logout', kind: 'action', icon: 'log-out' });
  });

  it('carries the whole tree: names, kinds, icons and routes', () => {
    const [module] = toNavNodes([
      node('administration', 'module', [node('administration.basic', 'section', [node('administration.basic.companies', 'menu', [], '/administration/companies')])]),
    ]);

    const menu = module.children?.[0].children?.[0];
    expect(module).toMatchObject({ id: 'administration', label: 'ADMINISTRATION', kind: 'module', icon: 'building' });
    expect(menu).toEqual({ id: 'administration.basic.companies', label: 'ADMINISTRATION.BASIC.COMPANIES', kind: 'menu', icon: 'building', route: '/administration/companies' });
  });
});
