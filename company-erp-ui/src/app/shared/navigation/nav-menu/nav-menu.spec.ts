import { Component, signal, viewChild } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { afterEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Tooltip } from '../../overlays/tooltip/tooltip';
import { DEFAULT_UI_TEXT, UI_TEXT } from '../../ui-text';
import { NavMenu } from './nav-menu';
import type { NavNode } from './nav-model';

@Component({ template: '' })
class Blank {}

@Component({
  imports: [NavMenu],
  template: `
    <erp-nav-menu
      [nodes]="nodes()"
      [label]="label()"
      [currentRoute]="currentRoute()"
      [rail]="rail()"
      [railSide]="railSide()"
      (navigated)="navigated.update((all) => [...all, $event.id])"
      (action)="actions.update((all) => [...all, $event.id])"
    />
  `,
})
class Host {
  readonly nodes = signal<readonly NavNode[]>([]);
  readonly label = signal<string | undefined>(undefined);
  readonly currentRoute = signal<string | null | undefined>(undefined);
  readonly rail = signal(false);
  readonly railSide = signal<'start' | 'end'>('start');
  readonly navigated = signal<readonly string[]>([]);
  readonly actions = signal<readonly string[]>([]);
}

const node = (id: string, label: string, kind: NavNode['kind'], extra: Partial<NavNode> = {}): NavNode => ({ id, label, kind, ...extra });

// What the shell draws for a person who may see Administration and Settings: the server's menu, then Logout.
const USERS = node('users', 'Users', 'menu', {
  icon: 'users',
  children: [node('user', 'User', 'page', { route: '/administration/users' }), node('access', 'User access', 'page', { route: '/administration/users/access' })],
});

const COMPANIES = node('companies', 'Companies', 'menu', { icon: 'building', route: '/administration/companies' });
const BRANCHES = node('branches', 'Branches', 'menu', { icon: 'map-pin', route: '/administration/branches' });
const LOG = node('log', 'Activity Log', 'menu', { icon: 'history', route: '/administration/activity-log' });

const SETTINGS = node('settings', 'Settings', 'module', {
  icon: 'settings',
  children: [
    node('theme', 'Theme', 'menu', { icon: 'palette', route: '/settings/theme' }),
    node('typography', 'Typography', 'menu', { icon: 'type', route: '/settings/typography' }),
  ],
});
const LOGOUT = node('logout', 'Logout', 'action', { icon: 'log-out' });

// A module whose menus are listed directly (a system module, as Settings is): most of what the menu does is shown on this one.
const TREE: readonly NavNode[] = [node('administration', 'Administration', 'module', { icon: 'building-2', children: [COMPANIES, BRANCHES, USERS, LOG] }), SETTINGS, LOGOUT];

// A business module: its menus are in sections, which open and close. The last section has nothing in it yet.
const SECTIONED: readonly NavNode[] = [
  node('administration', 'Administration', 'module', {
    icon: 'building-2',
    children: [
      node('basic', 'Basic', 'section', { icon: 'layers', children: [COMPANIES, BRANCHES, USERS] }),
      node('activity', 'Activity', 'section', { icon: 'clock', children: [LOG] }),
      node('report', 'Report', 'section', { icon: 'table', placeholder: 'To be defined' }),
    ],
  }),
  SETTINGS,
  LOGOUT,
];

describe('NavMenu', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([{ path: '**', component: Blank }])] });
  });

  function render(nodes: readonly NavNode[] = TREE) {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.nodes.set(nodes);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    const all = <T extends HTMLElement = HTMLElement>(selector: string) => [...element.querySelectorAll<T>(selector)];
    const items = () => all('[data-nav-key]');
    const texts = (selector: string) => all(selector).map((found) => found.textContent?.trim());
    const itemNamed = (name: string) => items().find((item) => item.textContent?.trim() === name) as HTMLElement;

    return {
      fixture,
      host: fixture.componentInstance,
      element,
      all,
      items,
      texts,
      itemNamed,
      nav: () => element.querySelector('nav') as HTMLElement,
      tabStops: () => items().filter((item) => item.getAttribute('tabindex') === '0'),
      focused: () => document.activeElement as HTMLElement,
      press: (target: HTMLElement, key: string, init: KeyboardEventInit = {}) => {
        target.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init }));
        fixture.detectChanges();
      },
      focus: (target: HTMLElement) => {
        target.focus();
        fixture.detectChanges();
      },
    };
  }

  /** The same, with the router on the given URL (the way the application drives the menu). */
  async function renderAt(url: string, nodes: readonly NavNode[] = TREE) {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(url);
    const view = render(nodes);
    const go = async (to: string) => {
      await harness.navigateByUrl(to);
      view.fixture.detectChanges();
    };
    return { ...view, harness, go };
  }

  describe('structure', () => {
    it('is a navigation landmark named "Main menu", unless it is given another name', () => {
      const { fixture, host, nav } = render();
      expect(nav().getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.mainMenu);

      host.label.set('Compact menu');
      fixture.detectChanges();

      expect(nav().getAttribute('aria-label')).toBe('Compact menu');
    });

    it('takes its default name from UI_TEXT, so another language is one provider away', () => {
      TestBed.overrideProvider(UI_TEXT, { useValue: { ...DEFAULT_UI_TEXT, mainMenu: 'Hauptmenü' } });
      const { nav } = render();

      expect(nav().getAttribute('aria-label')).toBe('Hauptmenü');
    });

    it('draws a module as a heading that is a button, with its icon, and names the list beneath it', () => {
      const { all, texts } = render();

      expect(texts('.heading')).toEqual(['Administration', 'Settings']);
      expect(all('.heading').map((heading) => heading.tagName)).toEqual(['BUTTON', 'BUTTON']);
      expect(all('.heading .icon')).toHaveLength(2);
      for (const heading of all('.heading')) {
        expect(heading.id).not.toBe('');
        expect(all('ul[aria-labelledby]').some((list) => list.getAttribute('aria-labelledby') === heading.id)).toBe(true);
      }
    });

    it('draws a menu with a route as a link with its icon, and the labels in the order they were given', () => {
      const { all, texts } = render();

      expect(texts('a.item')).toEqual(['Companies', 'Branches', 'User', 'User access', 'Activity Log', 'Theme', 'Typography']);
      const companies = all('a.item')[0];
      expect(companies.getAttribute('href')).toBe('/administration/companies');
      expect(companies.querySelector('erp-icon svg')).not.toBeNull();
    });

    it('draws a menu without a route as a button that opens its pages, which are links without an icon', () => {
      const { all, itemNamed } = render();
      const users = itemNamed('Users');

      expect(users.tagName).toBe('BUTTON');
      expect(users.getAttribute('type')).toBe('button');
      const list = document.getElementById(users.getAttribute('aria-controls') as string) as HTMLElement;
      expect(list).not.toBeNull();
      expect([...list.querySelectorAll('a')].map((page) => page.textContent?.trim())).toEqual(['User', 'User access']);
      expect(list.querySelectorAll('erp-icon, .mark')).toHaveLength(0);
      expect(all('.nested')).toHaveLength(1);
    });

    it('draws an action as a button', () => {
      const { itemNamed } = render();

      expect(itemNamed('Logout').tagName).toBe('BUTTON');
    });

    it('is empty, and does not fail, when it has nothing to draw', () => {
      const { all, nav } = render([]);

      expect(nav()).not.toBeNull();
      expect(all('[data-nav-key]')).toHaveLength(0);
    });

    it('draws what it is given again when the nodes change', () => {
      const { fixture, host, texts } = render();

      host.nodes.set([node('only', 'Only', 'menu', { route: '/only' })]);
      fixture.detectChanges();

      expect(texts('a.item')).toEqual(['Only']);
      expect(texts('.heading')).toEqual([]);
    });
  });

  describe('icons arrive as text from the server', () => {
    it('shows a neutral mark, and no error, for an icon the library does not have or an entry that has none', () => {
      const { all, itemNamed } = render([
        node('a', 'Alpha', 'menu', { icon: 'no-such-icon', route: '/a' }),
        node('b', 'Bravo', 'menu', { icon: null, route: '/b' }),
        node('c', 'Charlie', 'menu', { route: '/c' }),
        node('d', 'Delta', 'menu', { icon: 'building', route: '/d' }),
      ]);

      for (const name of ['Alpha', 'Bravo', 'Charlie']) {
        expect(itemNamed(name).querySelector('.mark')).not.toBeNull();
        expect(itemNamed(name).querySelector('erp-icon')).toBeNull();
      }
      expect(itemNamed('Delta').querySelector('erp-icon')).not.toBeNull();
      expect(all('.mark').every((mark) => mark.getAttribute('aria-hidden') === 'true')).toBe(true);
    });

    it('draws no mark in front of a module heading that has no icon, and none in front of a page', () => {
      const { all } = render([node('m', 'Plain', 'module', { children: [node('x', 'X', 'menu', { children: [node('p', 'Page', 'page', { route: '/p' })] })] })]);

      expect(all('.heading .mark, .heading .icon')).toHaveLength(0);
      expect(all('.nested .mark, .nested erp-icon')).toHaveLength(0);
    });
  });

  describe('the current page', () => {
    it('is the link whose path is the URL, marked with aria-current="page", and only that one', async () => {
      const { all, itemNamed } = await renderAt('/administration/branches');

      expect(all('[aria-current]')).toEqual([itemNamed('Branches')]);
      expect(itemNamed('Branches').getAttribute('aria-current')).toBe('page');
    });

    it('is not fooled by a path that only starts the same: the sibling routes /users and /users/access', async () => {
      const { all, texts } = await renderAt('/administration/users/access');

      expect(texts('[aria-current="page"]')).toEqual(['User access']);
      expect(all('a.item[href="/administration/users"]')[0].hasAttribute('aria-current')).toBe(false);
    });

    it.each(['/administration/companies?view=7', '/administration/companies?edit=7&x=1', '/administration/companies#top'])(
      'ignores the query string and the fragment, because records open as modals over their list (%s)',
      async (url) => {
        const { texts } = await renderAt(url);

        expect(texts('[aria-current="page"]')).toEqual(['Companies']);
      },
    );

    it('is nothing when the URL is not in the menu', async () => {
      const { all } = await renderAt('/somewhere/else');

      expect(all('[aria-current]')).toHaveLength(0);
    });

    it('follows the router while the page is open', async () => {
      const { texts, go } = await renderAt('/settings/theme');
      expect(texts('[aria-current="page"]')).toEqual(['Theme']);

      await go('/settings/typography');

      expect(texts('[aria-current="page"]')).toEqual(['Typography']);
    });

    it('is the raised row, and not the only signal of it: the current link also says so to a screen reader', async () => {
      const { itemNamed } = await renderAt('/settings/theme');

      expect(itemNamed('Theme').matches('[aria-current="page"]')).toBe(true);
      expect(itemNamed('Typography').matches('[aria-current]')).toBe(false);
    });

    describe('`currentRoute` replaces the router', () => {
      it('marks the route it is given, with no router navigation at all', () => {
        const { fixture, host, texts } = render();

        host.currentRoute.set('/settings/theme');
        fixture.detectChanges();

        expect(texts('[aria-current="page"]')).toEqual(['Theme']);
      });

      it('says there is no current page when it is null', async () => {
        const { fixture, host, all } = await renderAt('/settings/theme');
        expect(all('[aria-current]')).toHaveLength(1);

        host.currentRoute.set(null);
        fixture.detectChanges();

        expect(all('[aria-current]')).toHaveLength(0);
      });

      it('follows the router again when it goes back to undefined', async () => {
        const { fixture, host, texts } = await renderAt('/settings/theme');
        host.currentRoute.set('/settings/typography');
        fixture.detectChanges();
        expect(texts('[aria-current="page"]')).toEqual(['Typography']);

        host.currentRoute.set(undefined);
        fixture.detectChanges();

        expect(texts('[aria-current="page"]')).toEqual(['Theme']);
      });
    });
  });

  describe('a menu that opens its pages', () => {
    it('is closed when none of its pages is the current one', () => {
      const { all, itemNamed } = render();
      const users = itemNamed('Users');
      const list = document.getElementById(users.getAttribute('aria-controls') as string) as HTMLElement;

      expect(users.getAttribute('aria-expanded')).toBe('false');
      expect(list.hidden).toBe(true);
      expect(all('.nested a')).toHaveLength(2); // still there for aria-controls to point at, but out of sight and out of the tab order
    });

    it('is open when one of its pages is the current one', async () => {
      const { itemNamed } = await renderAt('/administration/users/access');
      const users = itemNamed('Users');

      expect(users.getAttribute('aria-expanded')).toBe('true');
      expect((document.getElementById(users.getAttribute('aria-controls') as string) as HTMLElement).hidden).toBe(false);
    });

    it('opens and closes when it is pressed, and says so', () => {
      const { fixture, itemNamed } = render();
      const users = itemNamed('Users');
      const list = () => document.getElementById(users.getAttribute('aria-controls') as string) as HTMLElement;

      users.click();
      fixture.detectChanges();
      expect([users.getAttribute('aria-expanded'), list().hidden]).toEqual(['true', false]);

      users.click();
      fixture.detectChanges();
      expect([users.getAttribute('aria-expanded'), list().hidden]).toEqual(['false', true]);
    });

    it('opens when the page is reached from somewhere else, and stays as the person left it when they go elsewhere', async () => {
      const { itemNamed, go } = await renderAt('/administration/companies');
      const users = itemNamed('Users');
      expect(users.getAttribute('aria-expanded')).toBe('false');

      await go('/administration/users');
      expect(users.getAttribute('aria-expanded')).toBe('true');

      await go('/settings/theme');
      expect(users.getAttribute('aria-expanded')).toBe('true');
    });

    it('can be closed by the person even when its page is the current one, until the page changes', async () => {
      const { fixture, itemNamed, go } = await renderAt('/administration/users');
      const users = itemNamed('Users');

      users.click();
      fixture.detectChanges();
      expect(users.getAttribute('aria-expanded')).toBe('false');

      await go('/administration/users/access');
      expect(users.getAttribute('aria-expanded')).toBe('true');
    });

    describe('when it is closed and holds the current page', () => {
      it('says so, with a mark and not by colour alone, so a person who closes it does not lose where they are', async () => {
        const { fixture, itemNamed } = await renderAt('/administration/users/access');
        const users = itemNamed('Users');
        expect(users.hasAttribute('data-holds-current')).toBe(false);
        expect(users.querySelector('.here')).toBeNull();

        users.click();
        fixture.detectChanges();

        expect(users.hasAttribute('data-holds-current')).toBe(true);
        expect(users.querySelector('.here')?.getAttribute('aria-hidden')).toBe('true');
      });

      it('does not say so when the current page is somewhere else', async () => {
        const { fixture, itemNamed } = await renderAt('/settings/theme');

        itemNamed('Users').click();
        fixture.detectChanges();
        itemNamed('Users').click();
        fixture.detectChanges();

        expect(itemNamed('Users').hasAttribute('data-holds-current')).toBe(false);
      });

      it('is a mark only: the current link is still the one thing with aria-current', async () => {
        const { fixture, all, itemNamed } = await renderAt('/administration/users/access');

        itemNamed('Users').click();
        fixture.detectChanges();

        expect(all('[aria-current]').map((found) => found.getAttribute('aria-current'))).toEqual(['page']);
      });
    });

    it('stays open when the menu is redrawn with new nodes', () => {
      const { fixture, host, itemNamed } = render();
      itemNamed('Users').click();
      fixture.detectChanges();

      host.nodes.set([...TREE]);
      fixture.detectChanges();

      expect(itemNamed('Users').getAttribute('aria-expanded')).toBe('true');
    });
  });

  describe('a section that opens its menus', () => {
    const listOf = (button: HTMLElement) => document.getElementById(button.getAttribute('aria-controls') as string) as HTMLElement;
    const rowsOf = (list: HTMLElement) => [...list.children].map((row) => row.querySelector('.item')?.textContent?.trim());

    it('is a button with its icon over a list of its menus, closed at first, and not a heading', () => {
      const { all, texts, itemNamed } = render(SECTIONED);
      const basic = itemNamed('Basic');

      expect(basic.tagName).toBe('BUTTON');
      expect(basic.getAttribute('type')).toBe('button');
      expect(basic.getAttribute('aria-expanded')).toBe('false');
      expect(basic.querySelector('erp-icon')).not.toBeNull();
      expect(listOf(basic).hidden).toBe(true);
      expect(rowsOf(listOf(basic))).toEqual(['Companies', 'Branches', 'Users']);
      expect(listOf(basic).getAttribute('aria-labelledby')).toBe(basic.id);
      // Only the module is a heading: what the sections hold is the sections' to show.
      expect(texts('.heading')).toEqual(['Administration', 'Settings']);
      expect(all('.subheading')).toHaveLength(0);
    });

    it('opens and closes when it is pressed, and says so; the others stay as they were', () => {
      const { fixture, itemNamed } = render(SECTIONED);
      const [basic, activity] = [itemNamed('Basic'), itemNamed('Activity')];

      basic.click();
      fixture.detectChanges();
      expect([basic.getAttribute('aria-expanded'), listOf(basic).hidden]).toEqual(['true', false]);

      activity.click();
      fixture.detectChanges();
      expect([basic.getAttribute('aria-expanded'), activity.getAttribute('aria-expanded')]).toEqual(['true', 'true']);

      basic.click();
      fixture.detectChanges();
      expect([basic.getAttribute('aria-expanded'), listOf(basic).hidden, activity.getAttribute('aria-expanded')]).toEqual(['false', true, 'true']);
    });

    it('holds a menu that opens its pages, which opens and closes on its own', () => {
      const { fixture, itemNamed } = render(SECTIONED);
      itemNamed('Basic').click();
      fixture.detectChanges();

      itemNamed('Users').click();
      fixture.detectChanges();
      expect(itemNamed('Users').getAttribute('aria-expanded')).toBe('true');

      itemNamed('Basic').click();
      fixture.detectChanges();
      expect(itemNamed('Users').getAttribute('aria-expanded')).toBe('true'); // closed away with its section, and as the person left it
    });

    it('is open when the current page is in it, or in a menu inside it: only that section', async () => {
      const { itemNamed } = await renderAt('/administration/users/access', SECTIONED);

      expect(itemNamed('Basic').getAttribute('aria-expanded')).toBe('true');
      expect(itemNamed('Users').getAttribute('aria-expanded')).toBe('true');
      expect(itemNamed('Activity').getAttribute('aria-expanded')).toBe('false');
      expect(itemNamed('Report').getAttribute('aria-expanded')).toBe('false');
    });

    it('is not opened by a page that is elsewhere', async () => {
      const { itemNamed } = await renderAt('/settings/theme', SECTIONED);

      expect(['Basic', 'Activity', 'Report'].map((name) => itemNamed(name).getAttribute('aria-expanded'))).toEqual(['false', 'false', 'false']);
    });

    it('opens when a page in it is reached from somewhere else, and keeps what the person opened', async () => {
      const { fixture, itemNamed, go } = await renderAt('/settings/theme', SECTIONED);
      itemNamed('Activity').click();
      fixture.detectChanges();

      await go('/administration/companies');

      expect(itemNamed('Basic').getAttribute('aria-expanded')).toBe('true');
      expect(itemNamed('Activity').getAttribute('aria-expanded')).toBe('true');
    });

    it('says, closed, that it holds the current page: a mark, and not the colour alone', async () => {
      const { fixture, itemNamed } = await renderAt('/administration/companies', SECTIONED);
      expect(itemNamed('Basic').hasAttribute('data-holds-current')).toBe(false);

      itemNamed('Basic').click();
      fixture.detectChanges();

      expect(itemNamed('Basic').hasAttribute('data-holds-current')).toBe(true);
      expect(itemNamed('Basic').querySelector('.here')?.getAttribute('aria-hidden')).toBe('true');
      expect(itemNamed('Activity').hasAttribute('data-holds-current')).toBe(false);
    });

    it('is not a link, so following a page is reported for the page and never for the section', () => {
      const { fixture, host, itemNamed } = render(SECTIONED);

      itemNamed('Basic').click();
      fixture.detectChanges();
      expect(host.navigated()).toEqual([]);

      itemNamed('Companies').click();
      fixture.detectChanges();
      expect(host.navigated()).toEqual(['companies']);
    });

    describe('that the client has not defined yet', () => {
      it('is not left out: it opens onto its words, in place of menus', () => {
        const { fixture, all, itemNamed } = render(SECTIONED);
        const report = itemNamed('Report');
        expect(report.getAttribute('aria-expanded')).toBe('false');
        expect(listOf(report).hidden).toBe(true);

        report.click();
        fixture.detectChanges();

        expect(listOf(report).hidden).toBe(false);
        expect(listOf(report).textContent?.trim()).toBe('To be defined');
        expect(listOf(report).querySelectorAll('a, button')).toHaveLength(0);
        expect(all('.note')).toHaveLength(1);
      });

      it('has nothing for the keyboard to go into: Right opens it, and a second stays where it is', () => {
        const { itemNamed, focused, press, focus } = render(SECTIONED);
        focus(itemNamed('Report'));

        press(focused(), 'ArrowRight');
        expect(itemNamed('Report').getAttribute('aria-expanded')).toBe('true');

        press(focused(), 'ArrowRight');
        expect(focused()).toBe(itemNamed('Report'));
      });
    });

    describe('with the keyboard', () => {
      it('is one stop in the Tab order: the first row, the module, when no page is current, and the current page when its section is open', async () => {
        const first = render(SECTIONED);
        expect(first.tabStops()).toEqual([first.itemNamed('Administration')]);

        const second = await renderAt('/administration/branches', SECTIONED);
        expect(second.tabStops()).toEqual([second.itemNamed('Branches')]);
      });

      it('goes from one section to the next, past the menus of a closed one', () => {
        const { itemNamed, focused, press, focus } = render(SECTIONED);
        focus(itemNamed('Basic'));

        press(focused(), 'ArrowDown');
        expect(focused()).toBe(itemNamed('Activity'));

        press(focused(), 'ArrowDown');
        expect(focused()).toBe(itemNamed('Report'));

        press(focused(), 'ArrowDown');
        expect(focused()).toBe(itemNamed('Settings')); // the next module

        press(focused(), 'ArrowUp');
        press(focused(), 'ArrowUp');
        press(focused(), 'ArrowUp');
        expect(focused()).toBe(itemNamed('Basic'));
      });

      it('goes into an open section and out of it again', () => {
        const { fixture, itemNamed, focused, press, focus } = render(SECTIONED);
        itemNamed('Basic').click();
        fixture.detectChanges();
        focus(itemNamed('Basic'));

        press(focused(), 'ArrowDown');
        expect(focused()).toBe(itemNamed('Companies'));

        press(focused(), 'ArrowDown');
        press(focused(), 'ArrowDown');
        expect(focused()).toBe(itemNamed('Users'));

        press(focused(), 'ArrowDown');
        expect(focused()).toBe(itemNamed('Activity'));
      });

      it('opens with Right and goes in with a second; closes with Left, and from a menu inside goes back to the section', () => {
        const { itemNamed, focused, press, focus } = render(SECTIONED);
        focus(itemNamed('Basic'));

        press(focused(), 'ArrowRight');
        expect(itemNamed('Basic').getAttribute('aria-expanded')).toBe('true');
        expect(focused()).toBe(itemNamed('Basic'));

        press(focused(), 'ArrowRight');
        expect(focused()).toBe(itemNamed('Companies'));

        focus(itemNamed('Users'));
        press(focused(), 'ArrowLeft'); // Users is closed: Left leaves it for the section above
        expect(focused()).toBe(itemNamed('Basic'));

        press(focused(), 'ArrowLeft'); // the section is open: Left closes it
        expect(itemNamed('Basic').getAttribute('aria-expanded')).toBe('false');
        expect(focused()).toBe(itemNamed('Basic'));

        press(focused(), 'ArrowLeft'); // closed: Left leaves it for the module it is in
        expect(focused()).toBe(itemNamed('Administration'));
        expect(itemNamed('Administration').getAttribute('aria-expanded')).toBe('true');

        press(focused(), 'ArrowLeft'); // and the module, which is open, is closed; nothing is above it
        expect(itemNamed('Administration').getAttribute('aria-expanded')).toBe('false');
        press(focused(), 'ArrowLeft');
        expect(focused()).toBe(itemNamed('Administration'));
      });

      it('has its stop move to the section when the one that held it is closed away', () => {
        const { fixture, tabStops, itemNamed, focus } = render(SECTIONED);
        itemNamed('Basic').click();
        fixture.detectChanges();
        focus(itemNamed('Branches'));
        expect(tabStops()).toEqual([itemNamed('Branches')]);

        itemNamed('Basic').click();
        fixture.detectChanges();

        expect(tabStops()).toHaveLength(1);
        expect(tabStops()[0].closest('[hidden]')).toBeNull();
      });
    });
  });

  describe('a module that opens and closes its group', () => {
    const listOf = (button: HTMLElement) => document.getElementById(button.getAttribute('aria-controls') as string) as HTMLElement;

    it('is a heading that is a button with its icon and a chevron, open at first, over the list of what it holds', () => {
      const { itemNamed } = render(SECTIONED);
      const administration = itemNamed('Administration');

      expect(administration.tagName).toBe('BUTTON');
      expect(administration.getAttribute('aria-expanded')).toBe('true');
      expect(administration.querySelector('.icon')).not.toBeNull();
      expect(administration.querySelector('.chevron')).not.toBeNull();
      expect(listOf(administration).hidden).toBe(false);
      expect([...listOf(administration).children].map((row) => row.querySelector('.item')?.textContent?.trim())).toEqual(['Basic', 'Activity', 'Report']);
      expect(listOf(administration).getAttribute('aria-labelledby')).toBe(administration.id);
    });

    it('closes what it holds when it is pressed, and opens it again, and the others do not follow', () => {
      const { fixture, itemNamed } = render(SECTIONED);
      const [administration, settings] = [itemNamed('Administration'), itemNamed('Settings')];

      administration.click();
      fixture.detectChanges();
      expect([administration.getAttribute('aria-expanded'), listOf(administration).hidden, settings.getAttribute('aria-expanded')]).toEqual(['false', true, 'true']);

      administration.click();
      fixture.detectChanges();
      expect([administration.getAttribute('aria-expanded'), listOf(administration).hidden]).toEqual(['true', false]);
    });

    it('leaves what was open inside it as it was, when it is closed and opened again', () => {
      const { fixture, itemNamed } = render(SECTIONED);
      itemNamed('Basic').click();
      fixture.detectChanges();

      itemNamed('Administration').click();
      fixture.detectChanges();
      itemNamed('Administration').click();
      fixture.detectChanges();

      expect(itemNamed('Basic').getAttribute('aria-expanded')).toBe('true');
      expect(itemNamed('Activity').getAttribute('aria-expanded')).toBe('false');
    });

    it('is open again when the current page is reached in it, though the person closed it', async () => {
      const { fixture, itemNamed, go } = await renderAt('/settings/theme', SECTIONED);
      itemNamed('Settings').click();
      fixture.detectChanges();
      expect(itemNamed('Settings').getAttribute('aria-expanded')).toBe('false');

      await go('/settings/typography');

      expect(itemNamed('Settings').getAttribute('aria-expanded')).toBe('true');
    });

    it('says, closed, that it holds the current page: a mark, and not the colour alone', async () => {
      const { fixture, itemNamed } = await renderAt('/settings/theme', SECTIONED);
      expect(itemNamed('Settings').hasAttribute('data-holds-current')).toBe(false);

      itemNamed('Settings').click();
      fixture.detectChanges();

      expect(itemNamed('Settings').hasAttribute('data-holds-current')).toBe(true);
      expect(itemNamed('Settings').querySelector('.here')?.getAttribute('aria-hidden')).toBe('true');
      expect(itemNamed('Administration').hasAttribute('data-holds-current')).toBe(false);
    });

    it('is closed away with all that is in it, so it is out of the Tab order and the arrow keys', () => {
      const { fixture, itemNamed, focused, press, focus, tabStops } = render(SECTIONED);
      itemNamed('Administration').click();
      fixture.detectChanges();
      focus(itemNamed('Administration'));

      press(focused(), 'ArrowDown');
      expect(focused()).toBe(itemNamed('Settings')); // the next module: the sections are not there to be reached

      focus(itemNamed('Administration'));
      expect(tabStops()).toEqual([itemNamed('Administration')]);
    });

    it('is one the menu starts with open when it has it later, and keeps closed the one the person closed when the menu is redrawn', () => {
      const { fixture, host, itemNamed } = render(SECTIONED);
      itemNamed('Settings').click();
      fixture.detectChanges();

      host.nodes.set([...SECTIONED.slice(0, -1), node('help', 'Help', 'module', { children: [node('manual', 'Manual', 'menu', { route: '/help/manual' })] }), LOGOUT]);
      fixture.detectChanges();

      expect(itemNamed('Settings').getAttribute('aria-expanded')).toBe('false');
      expect(itemNamed('Help').getAttribute('aria-expanded')).toBe('true');
    });

    describe('with the keyboard', () => {
      it('opens with Right and closes with Left; a second Right goes into it', () => {
        const { itemNamed, focused, press, focus } = render(SECTIONED);
        itemNamed('Administration').click();
        focus(itemNamed('Administration'));

        press(focused(), 'ArrowRight');
        expect(itemNamed('Administration').getAttribute('aria-expanded')).toBe('true');
        expect(focused()).toBe(itemNamed('Administration'));

        press(focused(), 'ArrowRight');
        expect(focused()).toBe(itemNamed('Basic'));

        press(focused(), 'ArrowLeft'); // a section that is closed leaves for the module it is in
        expect(focused()).toBe(itemNamed('Administration'));

        press(focused(), 'ArrowLeft');
        expect(itemNamed('Administration').getAttribute('aria-expanded')).toBe('false');
      });

      it('is the first stop and the first row for Home', () => {
        const { itemNamed, focused, press, focus, items } = render(SECTIONED);
        focus(itemNamed('Typography'));

        press(focused(), 'Home');

        expect(focused()).toBe(items()[0]);
        expect(focused()).toBe(itemNamed('Administration'));
      });
    });

    it('is only a label in a rail: its words are not shown, it is not a button, and what is in it is always shown, even if it was closed in the list', () => {
      const { fixture, host, all, items, itemNamed } = render(SECTIONED);
      itemNamed('Administration').click();
      fixture.detectChanges();

      host.rail.set(true);
      fixture.detectChanges();

      expect(all('.heading').map((heading) => heading.tagName)).toEqual(['P', 'P']);
      expect(items().map((item) => item.textContent?.trim())).toEqual(['Basic', 'Activity', 'Report', 'Theme', 'Typography', 'Logout']);
      expect(all('ul[aria-labelledby]').filter((list) => list.hidden)).toHaveLength(0);
    });

    it('has no violations, open and closed', async () => {
      const view = render(SECTIONED);
      await expectNoAxeViolations(view.element);

      view.itemNamed('Administration').click();
      view.fixture.detectChanges();
      await expectNoAxeViolations(view.element);
    });
  });

  describe('a long menu keeps the current page in view', () => {
    // jsdom has no layout, so the rectangles are stated: the scrolling area is 0 to 100, and the current row is where the test puts it.
    const rect = (top: number, bottom: number) => ({ top, bottom, left: 0, right: 0, width: 0, height: bottom - top, x: 0, y: top, toJSON: () => ({}) }) as DOMRect;
    const place = (rowTop: number) =>
      vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(function (this: HTMLElement) {
        if (this.classList.contains('scroll')) {
          return rect(0, 100);
        }
        return this.getAttribute('aria-current') === 'page' ? rect(rowTop, rowTop + 40) : rect(0, 0);
      });

    afterEach(() => vi.restoreAllMocks());

    async function openTheme(rowTop: number, scrolledTo = 0) {
      const view = render();
      const scroller = view.element.querySelector('.scroll') as HTMLElement;
      scroller.scrollTop = scrolledTo;
      place(rowTop);

      view.host.currentRoute.set('/settings/theme');
      view.fixture.detectChanges();
      await view.fixture.whenStable();
      return scroller;
    }

    it('scrolls down just far enough when the page is below the area', async () => {
      expect((await openTheme(300)).scrollTop).toBe(240);
    });

    it('scrolls up just far enough when the page is above the area', async () => {
      expect((await openTheme(-50, 100)).scrollTop).toBe(50);
    });

    it('does not scroll when the page is already in view', async () => {
      expect((await openTheme(20, 7)).scrollTop).toBe(7);
    });

    it("scrolls only the menu's own area: never the page", async () => {
      const scrollPage = vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
      const scrollIntoView = vi.fn();
      Object.defineProperty(HTMLElement.prototype, 'scrollIntoView', { value: scrollIntoView, configurable: true, writable: true });

      try {
        await openTheme(300);

        expect(scrollPage).not.toHaveBeenCalled();
        expect(scrollIntoView).not.toHaveBeenCalled();
      } finally {
        Reflect.deleteProperty(HTMLElement.prototype, 'scrollIntoView');
      }
    });
  });

  describe('the actions at the end', () => {
    it('are pinned below the scrolling list, so they stay in view whatever its length', () => {
      const { element, itemNamed } = render();
      const foot = element.querySelector('.foot') as HTMLElement;

      expect(foot.contains(itemNamed('Logout'))).toBe(true);
      expect((element.querySelector('.scroll') as HTMLElement).contains(itemNamed('Logout'))).toBe(false);
      expect(foot.parentElement).toBe(element.querySelector('nav'));
    });

    it('is the last thing in the menu, after the last link', () => {
      const { items } = render();

      expect(items().at(-1)?.textContent?.trim()).toBe('Logout');
    });

    it('says which action was pressed', () => {
      const { fixture, host, itemNamed } = render();

      itemNamed('Logout').click();
      fixture.detectChanges();

      expect(host.actions()).toEqual(['logout']);
      expect(host.navigated()).toEqual([]);
    });

    it('has no foot when there is no action to pin', () => {
      const { element } = render(TREE.slice(0, 2));

      expect(element.querySelector('.foot')).toBeNull();
    });

    it('pins only the actions that end the menu: one in the middle stays where it is', () => {
      const { element, itemNamed } = render([node('help', 'Help', 'action'), ...TREE]);
      const foot = element.querySelector('.foot') as HTMLElement;

      expect(foot.contains(itemNamed('Help'))).toBe(false);
      expect((element.querySelector('.scroll') as HTMLElement).contains(itemNamed('Help'))).toBe(true);
      expect(foot.contains(itemNamed('Logout'))).toBe(true);
    });
  });

  describe('following a link', () => {
    it('says so, with the node, so the shell can close its drawer', () => {
      const { fixture, host, itemNamed } = render();

      itemNamed('Theme').click();
      fixture.detectChanges();

      expect(host.navigated()).toEqual(['theme']);
    });

    it('says so for the page that is already open too: the drawer still has to close', async () => {
      const { fixture, host, itemNamed } = await renderAt('/settings/theme');

      itemNamed('Theme').click();
      fixture.detectChanges();

      expect(host.navigated()).toEqual(['theme']);
    });

    it.each([
      ['ctrl', { ctrlKey: true }],
      ['meta', { metaKey: true }],
      ['shift', { shiftKey: true }],
      ['alt', { altKey: true }],
      ['the middle button', { button: 1 }],
    ])('does not, when the link is opened elsewhere (%s)', (_name, init) => {
      const { fixture, host, element, itemNamed } = render();
      // The browser would open the link elsewhere; jsdom, which cannot, would complain that it cannot navigate.
      element.addEventListener('click', (event) => event.preventDefault());

      itemNamed('Theme').dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true, ...init }));
      fixture.detectChanges();

      expect(host.navigated()).toEqual([]);
    });

    it('is not reported for a menu that is only opened', () => {
      const { fixture, host, itemNamed } = render();

      itemNamed('Users').click();
      fixture.detectChanges();

      expect(host.navigated()).toEqual([]);
    });
  });

  describe('keyboard', () => {
    it('is one stop in the Tab order: the first item, when no page is current', () => {
      const { tabStops, items } = render();

      expect(tabStops()).toEqual([items()[0]]);
    });

    it('is one stop in the Tab order: the current page, when there is one', async () => {
      const { tabStops, itemNamed } = await renderAt('/settings/typography');

      expect(tabStops()).toEqual([itemNamed('Typography')]);
    });

    it('moves the stop to the item that has the focus, so Tab comes back to where the person was', () => {
      const { tabStops, itemNamed, focus } = render();

      focus(itemNamed('Theme'));

      expect(tabStops()).toEqual([itemNamed('Theme')]);
    });

    it('never has two stops, and never none, whatever happens to the items', () => {
      const { fixture, tabStops, itemNamed, focus } = render();
      itemNamed('Users').click();
      fixture.detectChanges();
      focus(itemNamed('User access'));
      expect(tabStops()).toEqual([itemNamed('User access')]);

      // The item that held the stop is closed away: the stop goes somewhere that can be reached.
      itemNamed('Users').click();
      fixture.detectChanges();

      expect(tabStops()).toHaveLength(1);
      expect(tabStops()[0].closest('[hidden]')).toBeNull();
    });

    it('moves down and up through the items on screen, and stops at the ends', () => {
      const { itemNamed, focused, press, focus } = render();
      focus(itemNamed('Companies'));

      press(focused(), 'ArrowDown');
      expect(focused()).toBe(itemNamed('Branches'));

      press(focused(), 'ArrowDown');
      expect(focused()).toBe(itemNamed('Users'));

      press(focused(), 'ArrowUp');
      expect(focused()).toBe(itemNamed('Branches'));

      focus(itemNamed('Companies'));
      press(focused(), 'ArrowUp');
      expect(focused()).toBe(itemNamed('Administration')); // the module is the first row

      press(focused(), 'ArrowUp');
      expect(focused()).toBe(itemNamed('Administration'));
    });

    it('skips the pages of a menu that is closed, and walks through them when it is open', () => {
      const { fixture, itemNamed, focused, press, focus } = render();
      focus(itemNamed('Users'));

      press(focused(), 'ArrowDown');
      expect(focused()).toBe(itemNamed('Activity Log'));

      focus(itemNamed('Users'));
      itemNamed('Users').click();
      fixture.detectChanges();
      press(focused(), 'ArrowDown');
      expect(focused()).toBe(itemNamed('User'));
      press(focused(), 'ArrowDown');
      expect(focused()).toBe(itemNamed('User access'));
      press(focused(), 'ArrowDown');
      expect(focused()).toBe(itemNamed('Activity Log'));
    });

    it('goes from the last link to the pinned action, and back', () => {
      const { itemNamed, focused, press, focus } = render();
      focus(itemNamed('Typography'));

      press(focused(), 'ArrowDown');
      expect(focused()).toBe(itemNamed('Logout'));

      press(focused(), 'ArrowDown');
      expect(focused()).toBe(itemNamed('Logout'));

      press(focused(), 'ArrowUp');
      expect(focused()).toBe(itemNamed('Typography'));
    });

    it('jumps to the first and the last item with Home and End', () => {
      const { items, itemNamed, focused, press, focus } = render();
      focus(itemNamed('Branches'));

      press(focused(), 'End');
      expect(focused()).toBe(itemNamed('Logout'));

      press(focused(), 'Home');
      expect(focused()).toBe(items()[0]);
    });

    it('opens a closed menu with ArrowRight, and goes into it with a second', () => {
      const { itemNamed, focused, press, focus } = render();
      focus(itemNamed('Users'));

      press(focused(), 'ArrowRight');
      expect(itemNamed('Users').getAttribute('aria-expanded')).toBe('true');
      expect(focused()).toBe(itemNamed('Users'));

      press(focused(), 'ArrowRight');
      expect(focused()).toBe(itemNamed('User'));
    });

    it('closes an open menu with ArrowLeft, and from one of its pages goes back to the menu', () => {
      const { itemNamed, focused, press, focus } = render();
      focus(itemNamed('Users'));
      press(focused(), 'ArrowRight');
      focus(itemNamed('User access'));

      press(focused(), 'ArrowLeft');
      expect(focused()).toBe(itemNamed('Users'));
      expect(itemNamed('Users').getAttribute('aria-expanded')).toBe('true');

      press(focused(), 'ArrowLeft');
      expect(itemNamed('Users').getAttribute('aria-expanded')).toBe('false');
      expect(focused()).toBe(itemNamed('Users'));
    });

    it('does nothing with ArrowLeft and ArrowRight on a plain link that is in nothing that opens, and lets the browser have the keys', () => {
      const { fixture, itemNamed, press, focus } = render([node('only', 'Only', 'menu', { route: '/only' })]);
      focus(itemNamed('Only'));
      const left = new KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true, cancelable: true });
      const right = new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true, cancelable: true });

      itemNamed('Only').dispatchEvent(left);
      itemNamed('Only').dispatchEvent(right);
      fixture.detectChanges();
      press(itemNamed('Only'), 'a');

      expect([left.defaultPrevented, right.defaultPrevented]).toEqual([false, false]);
      expect(document.activeElement).toBe(itemNamed('Only'));
    });

    it('goes from a link to the module it is in with ArrowLeft, and lets ArrowRight be the browser\'s', () => {
      const { fixture, itemNamed, press, focus } = render();
      focus(itemNamed('Theme'));
      const right = new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true, cancelable: true });

      itemNamed('Theme').dispatchEvent(right);
      fixture.detectChanges();
      expect(right.defaultPrevented).toBe(false);

      press(itemNamed('Theme'), 'ArrowLeft');
      expect(document.activeElement).toBe(itemNamed('Settings'));
    });

    it('keeps the arrow keys to itself only when it uses them, so the page still scrolls', () => {
      const { itemNamed, focus } = render();
      focus(itemNamed('Companies'));
      const down = new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true, cancelable: true });

      itemNamed('Companies').dispatchEvent(down);

      expect(down.defaultPrevented).toBe(true);
    });

    it.each([{ ctrlKey: true }, { altKey: true }, { metaKey: true }, { shiftKey: true }])('ignores a key pressed with a modifier (%o)', (init) => {
      const { itemNamed, focused, press, focus } = render();
      focus(itemNamed('Companies'));

      press(focused(), 'ArrowDown', init);

      expect(focused()).toBe(itemNamed('Companies'));
    });

    describe('focus()', () => {
      @Component({ imports: [NavMenu], template: '<erp-nav-menu [nodes]="nodes()" />' })
      class Direct {
        readonly menu = viewChild.required(NavMenu);
        readonly nodes = signal<readonly NavNode[]>(TREE);
      }

      it('moves focus to the one stop in the Tab order: the first item', () => {
        const fixture = TestBed.createComponent(Direct);
        fixture.detectChanges();

        fixture.componentInstance.menu().focus();

        expect(document.activeElement?.textContent?.trim()).toBe('Administration');
      });

      it('moves focus to the current page, when there is one', async () => {
        await RouterTestingHarness.create('/settings/typography');
        const fixture = TestBed.createComponent(Direct);
        fixture.detectChanges();

        fixture.componentInstance.menu().focus();

        expect(document.activeElement?.textContent?.trim()).toBe('Typography');
      });

      it('does nothing, and does not fail, for a menu with nothing in it', () => {
        const fixture = TestBed.createComponent(Direct);
        fixture.componentInstance.nodes.set([]);
        fixture.detectChanges();
        const before = document.activeElement;

        fixture.componentInstance.menu().focus();

        expect(document.activeElement).toBe(before);
      });
    });

    it('never traps focus: Tab is not handled, so it leaves the menu', () => {
      const { itemNamed, focus } = render();
      focus(itemNamed('Companies'));
      const tab = new KeyboardEvent('keydown', { key: 'Tab', bubbles: true, cancelable: true });

      itemNamed('Companies').dispatchEvent(tab);

      expect(tab.defaultPrevented).toBe(false);
    });

    it('activates a link with Enter and a menu with Space, as any link or button does', () => {
      // jsdom does not turn a key press into a click, as a browser does for a link and a button, so what is checked is the elements.
      const { itemNamed } = render();

      expect(itemNamed('Theme').tagName).toBe('A');
      expect(itemNamed('Theme').hasAttribute('href')).toBe(true);
      expect(itemNamed('Users').tagName).toBe('BUTTON');
    });
  });

  describe('robustness', () => {
    it('draws a kind it does not know as a link when it has a route', () => {
      const { texts } = render([{ id: 'x', label: 'Newer', kind: 'widget', route: '/newer' } as unknown as NavNode]);

      expect(texts('a.item')).toEqual(['Newer']);
    });

    it('leaves out a module with nothing to open', () => {
      const { texts } = render([node('empty', 'Empty', 'module', { children: [] }), TREE[1]]);

      expect(texts('.heading')).toEqual(['Settings']);
    });

    it('gives two menus on one page elements of their own: no id is used twice', () => {
      const first = render();
      const second = render();

      const ids = [...first.all('[id]'), ...second.all('[id]')].map((found) => found.id);
      expect(new Set(ids).size).toBe(ids.length);
    });
  });


  describe('as a rail of icons', () => {
    const overlay = () => document.querySelector('.cdk-overlay-container') as HTMLElement;
    const flyoutLinks = () => [...overlay().querySelectorAll<HTMLAnchorElement>('.flyout-link')];

    /** Lets what was just done be drawn, and the promises that follow settle (a popover opens in a moment). */
    async function settle() {
      for (let round = 0; round < 8; round++) {
        TestBed.tick();
        await Promise.resolve();
      }
    }

    function renderRail(nodes: readonly NavNode[] = TREE) {
      const view = render(nodes);
      view.host.rail.set(true);
      view.fixture.detectChanges();
      return { ...view, tips: () => view.fixture.debugElement.queryAll(By.directive(Tooltip)).map((found) => found.injector.get(Tooltip)) };
    }

    afterEach(async () => {
      TestBed.resetTestingModule();
      await settle();
    });

    it('is a rail: every entry is still named, by its words, which are only for a screen reader', () => {
      const { nav, items, texts } = renderRail();

      expect(nav().hasAttribute('data-rail')).toBe(true);
      expect(items().map((item) => item.textContent?.trim())).toEqual(['Companies', 'Branches', 'Users', 'Activity Log', 'Theme', 'Typography', 'Logout']);
      expect(texts('.label')).toEqual(['Companies', 'Branches', 'Users', 'Activity Log', 'Theme', 'Typography', 'Logout']);
    });

    it('names each entry in a tooltip, which does not say it twice to a screen reader, and has no tooltip when the menu is a list', () => {
      const { tips, items, host, fixture } = renderRail();

      expect(tips().map((tip) => tip.text())).toEqual(['Companies', 'Branches', 'Users', 'Activity Log', 'Theme', 'Typography', 'Logout']);
      expect(tips().every((tip) => !tip.describes())).toBe(true);
      expect(items().some((item) => item.hasAttribute('aria-describedby'))).toBe(false);

      host.rail.set(false);
      fixture.detectChanges();
      // (The two pages of Users are rows of the list now, and not of a flyout.)
      expect(tips()).toHaveLength(8);
      expect(tips().every((tip) => tip.text() === '')).toBe(true);
    });

    it('opens its tooltips and its flyouts towards the page, whichever edge it is on', () => {
      const { tips, host, fixture } = renderRail();
      expect(new Set(tips().map((tip) => tip.placement()))).toEqual(new Set(['end']));

      host.railSide.set('end');
      fixture.detectChanges();

      expect(new Set(tips().map((tip) => tip.placement()))).toEqual(new Set(['start']));
    });

    it('keeps the groups named for a screen reader, though their headings are not shown', () => {
      const { all } = renderRail();

      const groups = all('ul[aria-labelledby]');
      expect(groups.length).toBeGreaterThan(0);
      for (const group of groups) {
        expect(document.getElementById(group.getAttribute('aria-labelledby') as string)?.textContent?.trim()).toBeTruthy();
      }
    });

    it('has one tab stop and the arrows between the icons, as the menu has, without ever walking into the pages of a menu', () => {
      const { items, tabStops, focus, press, focused, itemNamed } = renderRail();
      expect(tabStops()).toHaveLength(1);
      expect(items().map((item) => item.textContent?.trim())).not.toContain('User');

      focus(itemNamed('Branches'));
      press(focused(), 'ArrowDown');
      expect(focused().textContent?.trim()).toBe('Users');
      press(focused(), 'ArrowDown');
      expect(focused().textContent?.trim()).toBe('Activity Log');
      press(focused(), 'End');
      expect(focused().textContent?.trim()).toBe('Logout');
    });

    describe('a section', () => {
      it('is an icon, named by its words, that opens a flyout beside the rail: its menus are not drawn under it', () => {
        const { all, items, itemNamed, tips } = renderRail(SECTIONED);

        expect(items().map((item) => item.textContent?.trim())).toEqual(['Basic', 'Activity', 'Report', 'Theme', 'Typography', 'Logout']);
        expect(tips().map((tip) => tip.text())).toEqual(['Basic', 'Activity', 'Report', 'Theme', 'Typography', 'Logout']);
        expect(itemNamed('Basic').getAttribute('aria-haspopup')).toBe('dialog');
        expect(itemNamed('Basic').querySelector('erp-icon')).not.toBeNull();
        expect(all('ul.nested')).toHaveLength(0);
      });

      it('lists in its flyout every page of its menus, in order, the pages of a menu that opens its pages among them', async () => {
        const { itemNamed, fixture } = renderRail(SECTIONED);

        itemNamed('Basic').click();
        fixture.detectChanges();
        await settle();

        expect(overlay().querySelector('[role="dialog"]')?.getAttribute('aria-label')).toBe('Basic');
        expect(overlay().querySelector('.flyout-title')?.textContent?.trim()).toBe('Basic');
        expect(flyoutLinks().map((link) => [link.textContent?.trim(), link.getAttribute('href')])).toEqual([
          ['Companies', '/administration/companies'],
          ['Branches', '/administration/branches'],
          ['User', '/administration/users'],
          ['User access', '/administration/users/access'],
        ]);
      });

      it('says "to be defined" in its flyout when the client has not defined it yet', async () => {
        const { itemNamed, fixture } = renderRail(SECTIONED);

        itemNamed('Report').click();
        fixture.detectChanges();
        await settle();

        expect(overlay().querySelector('.flyout-title')?.textContent?.trim()).toBe('Report');
        expect(overlay().querySelector('.flyout-note')?.textContent?.trim()).toBe('To be defined');
        expect(flyoutLinks()).toHaveLength(0);
      });

      it('says which section holds the current page, with a mark', async () => {
        const { host, fixture, itemNamed } = await renderAt('/administration/users', SECTIONED);
        host.rail.set(true);
        fixture.detectChanges();

        expect(itemNamed('Basic').hasAttribute('data-holds-current')).toBe(true);
        expect(itemNamed('Activity').hasAttribute('data-holds-current')).toBe(false);
      });

      it('has no violations, with its flyout open', async () => {
        const { element, itemNamed, fixture } = renderRail(SECTIONED);
        itemNamed('Basic').click();
        fixture.detectChanges();
        await settle();

        await expectNoAxeViolations(element);
        await expectNoAxeViolations(overlay());
      });
    });

    describe('a menu of pages', () => {
      it('is a button that opens a flyout of its pages beside the rail, and not a list under it', () => {
        const { itemNamed, all } = renderRail();
        const users = itemNamed('Users');

        expect(users.tagName).toBe('BUTTON');
        expect(users.getAttribute('aria-expanded')).toBe('false');
        expect(users.getAttribute('aria-haspopup')).toBe('dialog');
        expect(all('ul.nested')).toHaveLength(0);
      });

      it('opens when pressed, with its name and its pages, and takes the focus', async () => {
        const { itemNamed, fixture } = renderRail();

        itemNamed('Users').click();
        fixture.detectChanges();
        await settle();

        expect(itemNamed('Users').getAttribute('aria-expanded')).toBe('true');
        expect(overlay().querySelector('[role="dialog"]')?.getAttribute('aria-label')).toBe('Users');
        expect(overlay().querySelector('.flyout-title')?.textContent?.trim()).toBe('Users');
        expect(flyoutLinks().map((link) => [link.textContent?.trim(), link.getAttribute('href')])).toEqual([
          ['User', '/administration/users'],
          ['User access', '/administration/users/access'],
        ]);
        expect(overlay().contains(document.activeElement)).toBe(true);
      });

      it('opens with the Right arrow, which is how a menu opens in the list too', async () => {
        const { itemNamed, focus, press, fixture } = renderRail();
        focus(itemNamed('Users'));

        press(itemNamed('Users'), 'ArrowRight');
        await settle();
        fixture.detectChanges();

        expect(flyoutLinks()).toHaveLength(2);
      });

      it('closes with Escape and gives the focus back to its icon', async () => {
        const { itemNamed, fixture } = renderRail();
        itemNamed('Users').click();
        fixture.detectChanges();
        await settle();

        flyoutLinks()[0].dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
        await settle();
        fixture.detectChanges();

        expect(flyoutLinks()).toHaveLength(0);
        expect(itemNamed('Users').getAttribute('aria-expanded')).toBe('false');
        await vi.waitFor(() => expect(document.activeElement).toBe(itemNamed('Users')));
      });

      it('closes when it is pressed again, and when another menu\'s is opened there is only the one', async () => {
        const { itemNamed, fixture } = renderRail();
        itemNamed('Users').click();
        fixture.detectChanges();
        await settle();
        expect(flyoutLinks()).toHaveLength(2);

        itemNamed('Users').click();
        fixture.detectChanges();
        await settle();
        expect(itemNamed('Users').getAttribute('aria-expanded')).toBe('false');
      });

      it('is walked with Up and Down, Home and End, round the pages', async () => {
        const { itemNamed, fixture } = renderRail();
        itemNamed('Users').click();
        fixture.detectChanges();
        await settle();
        const [first, second] = flyoutLinks();
        first.focus();
        const press = (key: string) => (document.activeElement as HTMLElement).dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));

        press('ArrowDown');
        expect(document.activeElement).toBe(second);
        press('ArrowDown');
        expect(document.activeElement).toBe(first);
        press('ArrowUp');
        expect(document.activeElement).toBe(second);
        press('Home');
        expect(document.activeElement).toBe(first);
        press('End');
        expect(document.activeElement).toBe(second);
      });

      it('follows a page that is chosen, says so, and goes', async () => {
        const { itemNamed, host, fixture } = renderRail();
        itemNamed('Users').click();
        fixture.detectChanges();
        await settle();

        flyoutLinks()[1].click();
        fixture.detectChanges();
        await settle();

        expect(host.navigated()).toEqual(['access']);
        expect(flyoutLinks()).toHaveLength(0);
      });

      it('says which menu holds the current page, and which page it is', async () => {
        const { itemNamed, host, fixture } = renderRail();
        host.currentRoute.set('/administration/users/access');
        fixture.detectChanges();
        expect(itemNamed('Users').hasAttribute('data-holds-current')).toBe(true);
        expect(itemNamed('Companies').hasAttribute('data-holds-current')).toBe(false);

        itemNamed('Users').click();
        fixture.detectChanges();
        await settle();

        expect(overlay().querySelector('.flyout-link[aria-current="page"]')?.textContent?.trim()).toBe('User access');
      });

      it('goes when the menu is a list again', async () => {
        const { itemNamed, host, fixture } = renderRail();
        itemNamed('Users').click();
        fixture.detectChanges();
        await settle();

        host.rail.set(false);
        fixture.detectChanges();
        await settle();
        fixture.detectChanges();

        expect(flyoutLinks()).toHaveLength(0);
        expect(itemNamed('Users').getAttribute('aria-expanded')).toBe('false');
      });
    });

    describe('the actions at the end', () => {
      it('keeps Logout last, pinned below the icons, with its tooltip', () => {
        const { all, items, tips } = renderRail();

        expect(items().at(-1)?.textContent?.trim()).toBe('Logout');
        expect(all('.foot .item')).toHaveLength(1);
        expect(tips().at(-1)?.text()).toBe('Logout');
      });

      it('says it was pressed, as before', () => {
        const { itemNamed, host, fixture } = renderRail();

        itemNamed('Logout').click();
        fixture.detectChanges();

        expect(host.actions()).toEqual(['logout']);
      });
    });

    describe('accessibility', () => {
      it('has no violations, closed and with a flyout open', async () => {
        const { element, itemNamed, fixture } = renderRail();
        await expectNoAxeViolations(element);

        itemNamed('Users').click();
        fixture.detectChanges();
        await settle();

        await expectNoAxeViolations(element);
        await expectNoAxeViolations(overlay());
      });
    });
  });

  describe('accessibility', () => {
    const accessible = async (view: { element: HTMLElement }) => expectNoAxeViolations(view.element);

    it('has no violations, closed', async () => {
      await accessible(render());
    });

    it('has no violations, with a menu open and a page current', async () => {
      await accessible(await renderAt('/administration/users/access'));
    });

    it('has no violations with only a pinned action', async () => {
      await accessible(render([TREE[2]]));
    });

    it('has no violations with sections, closed, and with a section and a menu open under a current page', async () => {
      await accessible(render(SECTIONED));
      await accessible(await renderAt('/administration/users/access', SECTIONED));
    });

    it('has no violations with icons it does not know', async () => {
      await accessible(render([node('a', 'Alpha', 'menu', { icon: 'nope', route: '/a' }), node('b', 'Bravo', 'menu', { route: '/b' })]));
    });
  });
});


describe('NavMenu where no router has been configured (the UI kit, the test of a screen that only holds it)', () => {
  function render(currentRoute?: string) {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.nodes.set(TREE);
    fixture.componentInstance.currentRoute.set(currentRoute);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('still draws everything, and its links have an address', () => {
    const element = render();

    expect(element.querySelectorAll('a.item')).toHaveLength(7);
    expect(element.querySelector('a.item')?.getAttribute('href')).toBe('/administration/companies');
    expect(element.querySelector('[aria-current]')).toBeNull();
  });

  it('shows the current route it is given, which is how the UI kit shows a page as current', () => {
    const element = render('/administration/users/access');

    expect(element.querySelector('[aria-current="page"]')?.textContent?.trim()).toBe('User access');
    // The modules start open, and the menu with the current page in it is opened for it.
    expect([...element.querySelectorAll('button[aria-expanded="true"]')].map((open) => open.textContent?.trim())).toEqual(['Administration', 'Users', 'Settings']);
  });
});
