import { UrlTree } from '@angular/router';
import { buildNavTree, focusableEntries, linkEntries, type NavNode } from './nav-model';

const parse = (route: string): UrlTree => Object.assign(new UrlTree(), { route });
const routeOf = (url: UrlTree | null): string | undefined => (url as (UrlTree & { route?: string }) | null)?.route;

const node = (id: string, kind: NavNode['kind'], extra: Partial<NavNode> = {}): NavNode => ({ id, label: id.toUpperCase(), kind, ...extra });

const build = (nodes: readonly NavNode[]) => buildNavTree(nodes, parse, 'menu');

describe('buildNavTree', () => {
  it('keeps the shape of the menu: modules hold sections, which open and close, hold menus, and a menu without a route holds pages', () => {
    const { body } = build([
      node('admin', 'module', {
        children: [
          node('basic', 'section', {
            children: [node('companies', 'menu', { route: '/companies' }), node('users', 'menu', { children: [node('user', 'page', { route: '/users' })] })],
          }),
        ],
      }),
    ]);

    expect(body.map((entry) => entry.type)).toEqual(['module']);
    const [section] = body[0].children;
    expect(section.type).toBe('expander');
    expect(section.showsIcon).toBe(true);
    expect(section.children.map((entry) => entry.type)).toEqual(['link', 'expander']);
    expect(section.children[1].children.map((entry) => entry.type)).toEqual(['link']);
  });

  describe('a section', () => {
    const tree = () =>
      build([
        node('admin', 'module', {
          children: [
            node('basic', 'section', {
              icon: 'layers',
              children: [node('companies', 'menu', { route: '/companies' }), node('users', 'menu', { children: [node('user', 'page', { route: '/users' })] })],
            }),
          ],
        }),
      ]).body[0].children[0];

    it('carries its icon, like a menu that opens its pages', () => {
      expect(tree().icon).toBe('layers');
    });

    it('is one of the expanders a menu inside it sits in, after its module, so that the page that is current opens it', () => {
      const section = tree();

      expect(section.expanders).toEqual(['admin']);
      expect(section.children[0].expanders).toEqual(['admin', 'admin/basic']);
      expect(section.children[1].expanders).toEqual(['admin', 'admin/basic']);
      expect(section.children[1].children[0].expanders).toEqual(['admin', 'admin/basic', 'admin/basic/users']);
    });

    it('is left out when nothing in it can be used, and has no words to say instead', () => {
      const { body } = build([node('admin', 'module', { children: [node('basic', 'section', { children: [node('x', 'menu')] })] })]);

      expect(body).toEqual([]);
    });
  });

  describe('a section that is not defined yet', () => {
    it('stays, with its words, when it is given them, so the structure of the module can be seen', () => {
      const { body } = build([
        node('admin', 'module', {
          children: [node('basic', 'section', { children: [node('companies', 'menu', { route: '/companies' })] }), node('report', 'section', { placeholder: 'To be defined' })],
        }),
      ]);

      const sections = body[0].children;
      expect(sections.map((section) => section.node.id)).toEqual(['basic', 'report']);
      expect(sections[1]).toMatchObject({ type: 'expander', showsIcon: true, children: [], placeholder: 'To be defined' });
      expect(sections[0].placeholder).toBeNull();
    });

    it('is left out like any other empty section when it has no words, or only spaces', () => {
      const { body } = build([
        node('admin', 'module', {
          children: [node('basic', 'section', { children: [node('companies', 'menu', { route: '/companies' })] }), node('report', 'section'), node('settings', 'section', { placeholder: '  ' })],
        }),
      ]);

      expect(body[0].children.map((section) => section.node.id)).toEqual(['basic']);
    });

    it('does not make a module out of nothing: only a section can be a placeholder', () => {
      expect(build([node('admin', 'module', { placeholder: 'To be defined' })]).body).toEqual([]);
      expect(build([node('admin', 'module', { children: [node('menu', 'menu', { placeholder: 'To be defined' })] })]).body).toEqual([]);
    });

    it('is something the keyboard stops at, to open it, though it holds no link', () => {
      const { body } = build([node('admin', 'module', { children: [node('report', 'section', { placeholder: 'To be defined' })] })]);

      expect(focusableEntries(body, new Set(['admin'])).map((entry) => entry.node.id)).toEqual(['admin', 'report']);
      expect(linkEntries(body)).toEqual([]);
    });
  });

  it('gives every entry a key made of its own id and those above it, so the same id in two places is two entries', () => {
    const { body } = build([
      node('a', 'module', { children: [node('same', 'menu', { route: '/one' })] }),
      node('b', 'module', { children: [node('same', 'menu', { route: '/two' })] }),
    ]);

    expect(body.flatMap((module) => module.children.map((entry) => entry.key))).toEqual(['a/same', 'b/same']);
  });

  it('gives every entry an id of its own for the elements that point at each other', () => {
    const { body } = build([node('a', 'module', { children: [node('x', 'menu', { route: '/x' }), node('y', 'menu', { route: '/y' })] })]);

    const ids = [body[0], ...body[0].children].map((entry) => entry.domId);
    expect(new Set(ids).size).toBe(3);
    expect(ids.every((id) => id.startsWith('menu-'))).toBe(true);
  });

  it('draws a menu with a route as a link, whatever else it carries, and parses its route', () => {
    const { body } = build([node('companies', 'menu', { route: '/companies?x=1', children: [node('ignored', 'page', { route: '/ignored' })] })]);

    expect(body[0].type).toBe('link');
    expect(body[0].children).toEqual([]);
    expect(routeOf(body[0].url)).toBe('/companies?x=1');
  });

  it('draws a page as a link without a place for an icon, and a menu as a link with one', () => {
    const { body } = build([node('m', 'menu', { route: '/m', icon: 'building' }), node('p', 'page', { route: '/p', icon: 'building' })]);

    expect([body[0].showsIcon, body[1].showsIcon]).toEqual([true, false]);
  });

  describe('leaves out what cannot be used', () => {
    it.each([
      ['a module with nothing in it', node('m', 'module', { children: [] })],
      ['a module that only holds things that are left out', node('m', 'module', { children: [node('s', 'section', { children: [node('x', 'menu')] })] })],
      ['a menu with no route and no pages', node('m', 'menu')],
      ['a menu with a blank route and no pages', node('m', 'menu', { route: '   ' })],
      ['a page with no route', node('p', 'page')],
      ['a page with a null route', node('p', 'page', { route: null })],
    ])('%s', (_name, entry) => {
      expect(build([entry])).toEqual({ body: [], pinned: [], openByDefault: [] });
    });

    it('but keeps the module when one thing in it can be used', () => {
      const { body } = build([node('m', 'module', { children: [node('x', 'menu'), node('y', 'menu', { route: '/y' })] })]);

      expect(body[0].children.map((entry) => entry.node.id)).toEqual(['y']);
    });
  });

  it('draws a kind it does not know as a link when it has a route, and not at all when it has none', () => {
    const unknown = (id: string, route?: string) => ({ id, label: id, kind: 'widget', route }) as unknown as NavNode;

    const { body } = build([unknown('with', '/with'), unknown('without')]);

    expect(body.map((entry) => [entry.node.id, entry.type])).toEqual([['with', 'link']]);
  });

  describe('icons arrive as text from the server', () => {
    it.each([
      ['a name the library has', 'building', 'building'],
      ['a name it does not have', 'no-such-icon', null],
      ['a name that is a property of every object', 'constructor', null],
      ['an empty name', '', null],
      ['null', null, null],
      ['nothing', undefined, null],
    ])('%s', (_name, icon, expected) => {
      const { body } = build([node('m', 'menu', { route: '/m', icon })]);

      expect(body[0].icon).toBe(expected);
    });
  });

  describe('the modules, which start open', () => {
    it('are named by their keys, and a module that is left out is not among them', () => {
      const { openByDefault } = build([
        node('a', 'module', { children: [node('s', 'section', { children: [node('x', 'menu', { route: '/x' })] })] }),
        node('empty', 'module'),
        node('b', 'module', { children: [node('y', 'menu', { route: '/y' })] }),
        node('logout', 'action'),
      ]);

      expect(openByDefault).toEqual(['a', 'b']);
    });

    it('are none when the menu has none', () => {
      expect(build([node('m', 'menu', { route: '/m' })]).openByDefault).toEqual([]);
    });
  });

  describe('the actions at the end', () => {
    const action = (id: string) => node(id, 'action');
    const module = node('m', 'module', { children: [node('x', 'menu', { route: '/x' })] });

    it('are pinned, in their order', () => {
      const { body, pinned } = build([module, action('help'), action('logout')]);

      expect(body.map((entry) => entry.node.id)).toEqual(['m']);
      expect(pinned.map((entry) => entry.node.id)).toEqual(['help', 'logout']);
    });

    it('stay in place when something follows them', () => {
      const { body, pinned } = build([action('first'), module, action('logout')]);

      expect(body.map((entry) => entry.node.id)).toEqual(['first', 'm']);
      expect(pinned.map((entry) => entry.node.id)).toEqual(['logout']);
    });

    it('are the whole menu when nothing else is there', () => {
      expect(build([action('logout')])).toMatchObject({ body: [], pinned: [{ type: 'action' }] });
    });

    it('are not pinned when they are inside a module', () => {
      const { body, pinned } = build([node('m', 'module', { children: [action('inside')] })]);

      expect(pinned).toEqual([]);
      expect(body[0].children.map((entry) => entry.type)).toEqual(['action']);
    });

    it('are pinned even when what came before them was left out', () => {
      const { body, pinned } = build([node('empty', 'module'), action('logout')]);

      expect(body).toEqual([]);
      expect(pinned).toHaveLength(1);
    });
  });
});

describe('focusableEntries', () => {
  const { body, pinned } = build([
    node('m', 'module', {
      children: [
        node('s', 'section', {
          children: [
            node('a', 'menu', { route: '/a' }),
            node('users', 'menu', { children: [node('u1', 'page', { route: '/u1' }), node('u2', 'page', { route: '/u2' })] }),
            node('b', 'menu', { route: '/b' }),
          ],
        }),
      ],
    }),
    node('logout', 'action'),
  ]);
  const ids = (open: string[]) => focusableEntries([...body, ...pinned], new Set(open)).map((entry) => entry.node.id);

  it('walks the items on screen in order, and the pinned actions last: a closed module hides everything that is in it', () => {
    expect(ids([])).toEqual(['m', 'logout']);
  });

  it('adds what a module or an expander holds when it is open, right after it: the sections of a module, the menus of a section, the pages of a menu', () => {
    expect(ids(['m'])).toEqual(['m', 's', 'logout']);
    expect(ids(['m', 'm/s'])).toEqual(['m', 's', 'a', 'users', 'b', 'logout']);
    expect(ids(['m', 'm/s', 'm/s/users'])).toEqual(['m', 's', 'a', 'users', 'u1', 'u2', 'b', 'logout']);
  });

  it('does not show what is open inside what is closed', () => {
    expect(ids(['m/s/users'])).toEqual(['m', 'logout']);
    expect(ids(['m/s'])).toEqual(['m', 'logout']);
    expect(ids(['m', 'm/s/users'])).toEqual(['m', 's', 'logout']);
  });

  it('knows nothing of an open entry that is not there', () => {
    expect(ids(['gone'])).toEqual(['m', 'logout']);
    expect(ids(['m', 'm/s', 'gone'])).toEqual(['m', 's', 'a', 'users', 'b', 'logout']);
  });

  it('in a rail has no module to stop at, and stops at each section and menu without walking into it: what they hold is in their flyouts', () => {
    const rail = (open: string[]) => focusableEntries([...body, ...pinned], new Set(open), true).map((entry) => entry.node.id);

    expect(rail([])).toEqual(['s', 'logout']);
    expect(rail(['m', 'm/s', 'm/s/users'])).toEqual(['s', 'logout']);
  });
});

describe('linkEntries', () => {
  it('finds every link, including those in an expander that is closed, and no other entry', () => {
    const { body } = build([
      node('m', 'module', {
        children: [node('a', 'menu', { route: '/a' }), node('users', 'menu', { children: [node('u1', 'page', { route: '/u1' })] }), node('x', 'action')],
      }),
    ]);

    expect(linkEntries(body).map((entry) => entry.node.id)).toEqual(['a', 'u1']);
  });

  it('records the expanders a link is inside, outermost first', () => {
    const { body } = build([node('m', 'module', { children: [node('users', 'menu', { children: [node('u1', 'page', { route: '/u1' })] })] })]);

    expect(linkEntries(body)[0].expanders).toEqual(['m', 'm/users']);
  });

  it('counts the module and the section a link is in among them, the module first', () => {
    const { body } = build([
      node('m', 'module', { children: [node('s', 'section', { children: [node('users', 'menu', { children: [node('u1', 'page', { route: '/u1' })] }), node('a', 'menu', { route: '/a' })] })] }),
    ]);

    expect(linkEntries(body).map((entry) => [entry.node.id, entry.expanders])).toEqual([
      ['u1', ['m', 'm/s', 'm/s/users']],
      ['a', ['m', 'm/s']],
    ]);
  });
});
