import type { NavigationNode } from '@erp/core';
import { LOGOUT_NODE, UNDEFINED_SECTION, toNavNodes } from './nav-nodes';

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
  it('gives a section with nothing in it the words "to be defined", so it is shown and not dropped', () => {
    const [module] = toNavNodes([node('administration', 'module', [node('administration.report', 'section')])]);

    expect(module.children?.[0]).toMatchObject({ id: 'administration.report', kind: 'section', placeholder: UNDEFINED_SECTION });
    expect(UNDEFINED_SECTION).toBe('To be defined');
  });

  it('gives nothing but a section these words: not a module or a menu with nothing inside', () => {
    const [module, menuOwner] = toNavNodes([node('empty-module', 'module'), node('m', 'module', [node('m.menu', 'menu')])]);

    expect(module).not.toHaveProperty('placeholder');
    expect(menuOwner.children?.[0]).not.toHaveProperty('placeholder');
  });
});
