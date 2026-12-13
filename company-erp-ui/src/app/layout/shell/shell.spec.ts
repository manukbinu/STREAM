import { Component, computed, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { By } from '@angular/platform-browser';
import { RouterTestingHarness } from '@angular/router/testing';
import { AuthService, BrandingService, EMPTY_CONTEXT, InboxStore, NavigationService, WorkingContextStore, type ContextView, type InboxNotification, type NavigationNode, type SignedInUser } from '@erp/core';
import { APPEARANCE_STORAGE, ThemeService, type AppearanceStorage } from '@erp/theme';
import { NotificationService, Tooltip } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../testing/axe';
import { textOf } from '../../../testing/dom';
import { AppearanceSync } from '../appearance/appearance-sync';
import { ContextBar } from '../context-bar/context-bar';
import { Shell } from './shell';

@Component({ template: '<h1>A page</h1>' })
class PageStub {}

class MemoryStorage implements AppearanceStorage {
  value: string | null = null;
  read = () => this.value;
  write = (value: string) => {
    this.value = value;
  };
  clear = () => {
    this.value = null;
  };
}

const node = (code: string, name: string, kind: NavigationNode['kind'], route: string | null = null, items: NavigationNode[] = [], icon: string | null = null): NavigationNode => ({
  code,
  name,
  kind,
  icon,
  route,
  items,
});

const MENU: NavigationNode[] = [
  node('administration', 'Administration', 'module', null, [
    node('administration.basic', 'Basic', 'section', null, [node('administration.basic.companies', 'Companies', 'menu', '/administration/companies', [], 'building')], 'layers'),
  ], 'building-2'),
  node('settings', 'Settings', 'module', null, [node('settings.theme', 'Theme', 'menu', '/settings/theme', [], 'palette')], 'settings'),
];

describe('Shell', () => {
  const modules = signal<readonly NavigationNode[]>(MENU);
  const status = signal<'idle' | 'loading' | 'ready' | 'error'>('ready');
  const signOut = vi.fn(() => Promise.resolve());
  const save = vi.fn((): Promise<{ ok: boolean; error?: unknown }> => Promise.resolve({ ok: true }));
  /** The settings the organization has locked. */
  const locked = new Set<string>();
  const load = vi.fn();
  const contextView = signal<ContextView>(EMPTY_CONTEXT);
  const selectContext = vi.fn<(level: string, id: number | null) => Promise<{ ok: boolean }>>(() => Promise.resolve({ ok: true }));
  const retryContext = vi.fn();
  const logoUrl = signal<string | null>(null);
  const user = signal<Pick<SignedInUser, 'displayName' | 'email' | 'username'> | null>({ displayName: 'Ada Lovelace', email: 'ada@example.test', username: 'ada' });
  /** What the bell is given. */
  const told = signal<readonly InboxNotification[]>([]);
  const unread = signal(0);
  const loadInbox = vi.fn(() => Promise.resolve());

  function mediaQuery(compact: boolean) {
    const listeners = new Set<(event: MediaQueryListEvent) => void>();
    const query = {
      matches: compact,
      addEventListener: (_: string, listener: (event: MediaQueryListEvent) => void) => listeners.add(listener),
      removeEventListener: (_: string, listener: (event: MediaQueryListEvent) => void) => listeners.delete(listener),
    };
    window.matchMedia = vi.fn(() => query as unknown as MediaQueryList);
    return {
      set: (matches: boolean) => {
        query.matches = matches;
        listeners.forEach((listener) => listener({ matches } as MediaQueryListEvent));
      },
    };
  }

  beforeEach(() => {
    logoUrl.set(null);
    user.set({ displayName: 'Ada Lovelace', email: 'ada@example.test', username: 'ada' });
    told.set([]);
    unread.set(0);
    loadInbox.mockClear();
    modules.set(MENU);
    status.set('ready');
    signOut.mockClear();
    save.mockClear().mockResolvedValue({ ok: true });
    locked.clear();
    load.mockClear();
    contextView.set(EMPTY_CONTEXT);
    selectContext.mockClear();
    retryContext.mockClear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'change-password', component: PageStub },
          {
            path: '',
            component: Shell,
            children: [
              { path: '', component: PageStub },
              { path: 'settings/theme', component: PageStub },
              { path: 'administration/companies', component: PageStub },
            ],
          },
        ]),
        { provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() },
        { provide: AppearanceSync, useValue: { save, isLocked: (key: string) => locked.has(key) } },
        {
          provide: WorkingContextStore,
          useValue: {
            view: contextView,
            selection: computed(() => contextView().selection),
            key: () => '',
            company: () => null,
            branch: () => null,
            needsChoice: () => false,
            selectionRequests: () => 0,
            notice: () => null,
            dismissNotice: vi.fn(),
            select: selectContext,
            retry: retryContext,
          },
        },
        { provide: BrandingService, useValue: { displayName: () => 'Northwind Traders', loginPage: () => ({ logoUrl: logoUrl() }) } },
        { provide: AuthService, useValue: { user: () => user(), signOut, signingOut: () => false } },
        {
          provide: InboxStore,
          useValue: { items: told, unreadCount: unread, loading: () => false, error: () => null, load: loadInbox, markRead: vi.fn(() => Promise.resolve()), markAllRead: vi.fn(() => Promise.resolve()) },
        },
        {
          provide: NavigationService,
          useValue: {
            modules,
            status,
            load,
            trail: (url: string) => {
              const path = url.split(/[?#]/, 1)[0];
              return path === '/administration/companies' ? [MENU[0], MENU[0].items[0], MENU[0].items[0].items[0]] : path === '/settings/theme' ? [MENU[1], MENU[1].items[0]] : [];
            },
          },
        },
      ],
    });
  });

  afterEach(() => {
    delete (window as { matchMedia?: unknown }).matchMedia;
    [...document.documentElement.getAttributeNames()].forEach((attribute) => document.documentElement.removeAttribute(attribute));
  });

  async function open(url = '/') {
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    const element = harness.routeNativeElement as HTMLElement;
    return { harness, element, router: TestBed.inject(Router) };
  }

  const menu = (element: HTMLElement) => element.querySelector('nav') as HTMLElement;
  const button = (root: ParentNode, name: string) =>
    [...root.querySelectorAll('button')].find((candidate) => candidate.getAttribute('aria-label') === name || candidate.textContent?.trim() === name) as HTMLButtonElement;

  it('has a skip link first, the menu beside the page, and names the application after the company', async () => {
    const { element } = await open();

    expect(element.querySelector('a.skip-link')?.getAttribute('href')).toBe('#main-content');
    expect(textOf(element.querySelector('.brand') as HTMLElement)).toContain('Northwind Traders');
    expect(element.querySelector('main#main-content')).not.toBeNull();
    expect(element.querySelector('header')).not.toBeNull();
    expect(element.querySelector('h1')?.textContent).toBe('A page');
  });

  it('shows the logo of the sign-in page beside the name, and a mark of its own while there is none', async () => {
    const { harness, element } = await open();
    const brand = element.querySelector('.brand') as HTMLElement;
    expect(brand.querySelector('img')).toBeNull();
    expect(brand.querySelector('.mark')).not.toBeNull();

    logoUrl.set('/api/v1/public/media/7');
    harness.detectChanges();

    expect(brand.querySelector('img')?.getAttribute('src')).toBe('/api/v1/public/media/7');
    expect(brand.querySelector('.mark')).toBeNull();
  });

  it('shows the menu the server built, with Logout as the last entry', async () => {
    const { element } = await open();

    // A module and a section open and close, so they are buttons of the menu, with what is in them inside.
    const entries = [...menu(element).querySelectorAll('a, button')].map((entry) => textOf(entry as HTMLElement)).filter((text) => text);
    expect(entries).toEqual(['Administration', 'Basic', 'Companies', 'Settings', 'Theme', 'Logout']);
    expect(entries.at(-1)).toBe('Logout');
  });

  it('draws a module as a button that closes and opens its group, open at first', async () => {
    const { harness, element } = await open();
    const settings = button(menu(element), 'Settings');
    const theme = () => menu(element).querySelector('a[href="/settings/theme"]') as HTMLElement;

    expect(settings.getAttribute('aria-expanded')).toBe('true');
    expect(theme().closest('[hidden]')).toBeNull();

    settings.click();
    harness.detectChanges();

    expect(settings.getAttribute('aria-expanded')).toBe('false');
    expect(theme().closest('[hidden]')).not.toBeNull();
  });

  it('draws a section as a button that opens and closes its menus, closed until the page in it is the current one', async () => {
    const { harness, element } = await open();
    const basic = button(menu(element), 'Basic');

    expect(basic.getAttribute('aria-expanded')).toBe('false');
    expect(basic.querySelector('erp-icon')).not.toBeNull();

    basic.click();
    harness.detectChanges();

    expect(basic.getAttribute('aria-expanded')).toBe('true');
    expect(menu(element).querySelector('.subheading')).toBeNull();
  });

  it('has Logout and nothing else when the person may see nothing', async () => {
    modules.set([]);
    const { element } = await open();

    expect([...menu(element).querySelectorAll('a, button')].map((entry) => textOf(entry as HTMLElement))).toEqual(['Logout']);
  });

  it('signs out when Logout is pressed', async () => {
    const { element } = await open();

    button(menu(element), 'Logout').click();

    expect(signOut).toHaveBeenCalledOnce();
  });

  it('says where the person is, by the menu entry that leads to the page', async () => {
    const { element } = await open('/administration/companies');

    expect(textOf(element.querySelector('nav[aria-label="Breadcrumb"]') as HTMLElement)).toContain('Administration');
    expect(textOf(element.querySelector('nav[aria-label="Breadcrumb"]') as HTMLElement)).toContain('Companies');
    expect(element.querySelector('main')?.getAttribute('aria-label')).toBe('Companies');
  });

  it('says the menu is loading, and offers another try when it could not be loaded, and Logout is there either way', async () => {
    status.set('loading');
    const { harness, element } = await open();
    expect(element.querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(button(menu(element), 'Logout')).toBeTruthy();

    status.set('error');
    harness.detectChanges();
    expect(textOf(element)).toContain('The menu could not be loaded');
    button(element, 'Try again').click();
    expect(load).toHaveBeenCalledOnce();
    expect(button(menu(element), 'Logout')).toBeTruthy();
  });

  it('says there is no company yet, where the working context goes', async () => {
    const { element } = await open();

    expect(textOf(element.querySelector('erp-context-bar') as HTMLElement)).toContain('No company yet');
  });

  describe('the working context', () => {
    const READY: ContextView = {
      load: 'ready',
      companies: [
        { id: 1, label: 'Northwind Traders' },
        { id: 2, label: 'Contoso Ltd' },
      ],
      branches: [{ id: 11, label: 'Head office' }],
      years: [],
      periods: [],
      selection: { companyId: 1, branchId: 11, yearId: null, periodId: null },
    };

    const bar = (harness: RouterTestingHarness) => harness.fixture.debugElement.query(By.directive(ContextBar));

    it('shows what the store holds', async () => {
      contextView.set(READY);
      const { element } = await open();

      const text = textOf(element.querySelector('erp-context-bar') as HTMLElement);
      expect(text).toContain('Northwind Traders');
      expect(text).toContain('Head office');
    });

    it('sends the person\'s choice to the store', async () => {
      contextView.set(READY);
      const { harness } = await open();

      bar(harness).triggerEventHandler('selected', { level: 'company', id: 2 });

      expect(selectContext).toHaveBeenCalledExactlyOnceWith('company', 2);
    });

    it('says why when the server did not accept the choice, and keeps what was there', async () => {
      contextView.set(READY);
      selectContext.mockResolvedValue({ ok: false, error: { message: 'You cannot work in that company.' } } as never);
      const { harness } = await open();

      bar(harness).triggerEventHandler('selected', { level: 'company', id: 2 });

      await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['You cannot work in that company.']));
    });

    it('tries again when the header asks', async () => {
      contextView.set({ ...READY, load: 'error', message: 'The server is busy.' });
      const { harness } = await open();

      bar(harness).triggerEventHandler('retried', undefined);

      expect(retryContext).toHaveBeenCalledTimes(1);
    });

    it('has a place that tells a screen reader where the person now works', async () => {
      const { element } = await open();

      expect(element.querySelector('[role="status"][aria-live="polite"]')).not.toBeNull();
    });
  });

  describe('the account menu', () => {
    it('is for the person who is signed in', async () => {
      const { harness, element } = await open();

      button(element, 'Account menu').click();
      harness.detectChanges();

      const text = textOf(document.body);
      expect(text).toContain('Ada Lovelace');
      expect(text).toContain('ada@example.test');
      expect(text).toContain('Change password');
    });

    it('opens the change-password page, and remembers where the person was', async () => {
      const { harness, element, router } = await open('/settings/theme');
      button(element, 'Account menu').click();
      harness.detectChanges();

      ([...document.querySelectorAll('[role="menuitem"]')].find((item) => textOf(item as HTMLElement) === 'Change password') as HTMLElement).click();

      await vi.waitFor(() => expect(router.url).toBe('/change-password?returnUrl=%2Fsettings%2Ftheme'));
    });
  });

  describe('the notification bell', () => {
    it('is in the top bar, before the account menu, and says how many have not been read', async () => {
      unread.set(3);
      const { element } = await open();
      const tools = element.querySelector('.topbar .tools') as HTMLElement;

      const names = [...tools.querySelectorAll('button')].map((candidate) => candidate.getAttribute('aria-label'));
      expect(names.indexOf('Notifications, 3 unread')).toBeGreaterThan(-1);
      expect(names.indexOf('Notifications, 3 unread')).toBeLessThan(names.indexOf('Account menu'));
    });

    it('asks for what the person was told when it is opened', async () => {
      const { harness, element } = await open();

      button(element, 'Notifications').click();
      harness.detectChanges();

      expect(loadInbox).toHaveBeenCalledTimes(1);
    });

    it('is for the person who is signed in, and is not there for nobody', async () => {
      user.set(null);
      const { element } = await open();

      expect(element.querySelector('erp-inbox-menu')).toBeNull();
    });
  });

  describe('the theme switch', () => {
    it('changes the theme and keeps the choice', async () => {
      const { harness, element } = await open();

      button(element.querySelector('header') as HTMLElement, 'Dark').click();
      harness.detectChanges();

      expect(TestBed.inject(ThemeService).mode()).toBe('dark');
      expect(save).toHaveBeenCalledOnce();
    });

    it('does not put the person in a theme their own colours cannot be read in, and says why', async () => {
      const service = TestBed.inject(ThemeService);
      service.setMode('light');
      service.setSeed('text', '#3a2a10');
      const { harness, element } = await open();

      button(element.querySelector('header') as HTMLElement, 'Dark').click();
      harness.detectChanges();

      expect(service.mode()).toBe('light');
      expect(document.documentElement.getAttribute('data-theme')).toBe('light');
      expect(save).not.toHaveBeenCalled();
      await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['Your colours cannot be read in that theme, so it was not applied. Change them in Settings, then Theme.']));
    });

    it('is switched off when the organization has set the colour theme for everybody', async () => {
      locked.add('appearance.mode');
      const { harness, element } = await open();
      const header = element.querySelector('header') as HTMLElement;

      expect(button(header, 'Dark').disabled).toBe(true);
      button(header, 'Dark').click();
      harness.detectChanges();

      expect(TestBed.inject(ThemeService).mode()).toBe('light');
      expect(save).not.toHaveBeenCalled();
    });

    it('is on for everybody else', async () => {
      const { element } = await open();

      expect(button(element.querySelector('header') as HTMLElement, 'Dark').disabled).toBe(false);
    });

    it('says so when the choice could not be kept', async () => {
      save.mockResolvedValue({ ok: false, error: new Error('no') });
      const { harness, element } = await open();

      button(element.querySelector('header') as HTMLElement, 'Dark').click();
      harness.detectChanges();

      await vi.waitFor(() => expect(TestBed.inject(NotificationService).toasts().map((toast) => toast.message)).toEqual(['Your theme could not be saved. It will go back when you sign in again.']));
    });
  });


  describe('what the person chose for the sidebar and the top bar', () => {
    const shellOf = (element: HTMLElement) => element.querySelector('.shell') as HTMLElement;
    const theme = () => TestBed.inject(ThemeService);

    it('has the sidebar beside the page, at the start, and the top bar fixed, until the person says otherwise', async () => {
      const { element } = await open();

      expect(shellOf(element).getAttribute('data-layout')).toBe('expanded');
      expect(shellOf(element).getAttribute('data-side')).toBe('start');
      expect(shellOf(element).getAttribute('data-navbar')).toBe('fixed');
      expect(element.querySelector('erp-nav-menu nav')?.hasAttribute('data-rail')).toBe(false);
    });

    describe('a collapsed sidebar is a rail of icons', () => {
      it('is laid out as a rail, with the menu drawn as one', async () => {
        theme().patch({ sidebar: { state: 'collapsed' } });
        const { harness, element } = await open();
        harness.detectChanges();

        expect(shellOf(element).getAttribute('data-layout')).toBe('rail');
        expect(menu(element).hasAttribute('data-rail')).toBe(true);
        expect(element.querySelector('.menu-toggle')).not.toBeNull();
      });

      it('keeps every entry named for a screen reader, and names it for everyone else in a tooltip, Logout included', async () => {
        theme().patch({ sidebar: { state: 'collapsed' } });
        const { harness, element } = await open();
        harness.detectChanges();

        const entries = [...menu(element).querySelectorAll('a, button')].map((entry) => textOf(entry as HTMLElement)).filter((text) => text);
        expect(entries).toEqual(['Basic', 'Theme', 'Logout']); // a section is its icon: what is in it opens in a flyout

        const tips = harness.fixture.debugElement.queryAll(By.directive(Tooltip)).map((found) => found.injector.get(Tooltip).text());
        expect(tips).toEqual(expect.arrayContaining(['Basic', 'Theme', 'Logout']));
        expect(textOf(element.querySelector('.brand') as HTMLElement)).toContain('Northwind Traders');
        expect((element.querySelector('.name') as HTMLElement).classList.contains('visually-hidden')).toBe(true);
      });

      it('signs out from the rail, as from the menu', async () => {
        theme().patch({ sidebar: { state: 'collapsed' } });
        const { harness, element } = await open();
        harness.detectChanges();

        button(menu(element), 'Logout').click();

        expect(signOut).toHaveBeenCalledOnce();
      });

      it('has nothing an accessibility check can fault', async () => {
        theme().patch({ sidebar: { state: 'collapsed' } });
        const { harness, element } = await open('/administration/companies');
        harness.detectChanges();

        await expectNoAxeViolations(element);
      });

      it('is the expanded sidebar again when the person goes back', async () => {
        theme().patch({ sidebar: { state: 'collapsed' } });
        const { harness, element } = await open();
        harness.detectChanges();

        theme().patch({ sidebar: { state: 'expanded' } });
        harness.detectChanges();

        expect(shellOf(element).getAttribute('data-layout')).toBe('expanded');
        expect(menu(element).hasAttribute('data-rail')).toBe(false);
        expect((element.querySelector('.name') as HTMLElement).classList.contains('visually-hidden')).toBe(false);
      });
    });

    describe('a sidebar that is hidden until it is opened, on any width', () => {
      beforeEach(() => theme().patch({ sidebar: { state: 'overlay' } }));

      it('is a drawer on a wide window: out of reach until it is opened, and then the page is out of reach until it is closed', async () => {
        mediaQuery(false);
        const { harness, element } = await open();
        const shell = shellOf(element);
        expect(shell.getAttribute('data-layout')).toBe('drawer');
        expect(shell.getAttribute('data-drawer')).toBeNull();
        expect(element.querySelector('.main')?.hasAttribute('inert')).toBe(false);

        button(element, 'Open menu').click();
        harness.detectChanges();

        expect(shell.getAttribute('data-drawer')).toBe('open');
        expect(element.querySelector('.main')?.hasAttribute('inert')).toBe(true);
        await vi.waitFor(() => {
          harness.detectChanges();
          expect((element.querySelector('.sidebar') as HTMLElement).contains(document.activeElement)).toBe(true);
        });

        element.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
        harness.detectChanges();

        expect(shell.getAttribute('data-drawer')).toBeNull();
        expect(element.querySelector('.main')?.hasAttribute('inert')).toBe(false);
        await vi.waitFor(() => expect((element.querySelector('.menu-toggle') as HTMLElement).contains(document.activeElement)).toBe(true));
      });

      it('closes when a page is chosen, and when the scrim is pressed', async () => {
        mediaQuery(false);
        const { harness, element } = await open();
        const shell = shellOf(element);

        button(element, 'Open menu').click();
        harness.detectChanges();
        (element.querySelector('.scrim') as HTMLElement).click();
        harness.detectChanges();
        expect(shell.getAttribute('data-drawer')).toBeNull();

        button(element, 'Open menu').click();
        harness.detectChanges();
        (menu(element).querySelector('a[href="/settings/theme"]') as HTMLElement).click();
        await vi.waitFor(() => {
          harness.detectChanges();
          expect(shell.getAttribute('data-drawer')).toBeNull();
        });
      });

      it('stays shut while the page is used, and is not a rail', async () => {
        mediaQuery(false);
        const { element } = await open();

        expect(menu(element).hasAttribute('data-rail')).toBe(false);
        expect(element.querySelector('.main')?.hasAttribute('inert')).toBe(false);
      });

      it('closes by itself when the person puts the sidebar beside the page again, so nothing is left out of reach', async () => {
        mediaQuery(false);
        const { harness, element } = await open();
        button(element, 'Open menu').click();
        harness.detectChanges();
        expect(element.querySelector('.main')?.hasAttribute('inert')).toBe(true);

        theme().patch({ sidebar: { state: 'expanded' } });
        harness.detectChanges();

        expect(element.querySelector('.main')?.hasAttribute('inert')).toBe(false);
        expect(shellOf(element).getAttribute('data-drawer')).toBeNull();
        expect(shellOf(element).getAttribute('data-layout')).toBe('expanded');
      });

      it('keeps the skip link working', async () => {
        mediaQuery(false);
        const { element } = await open();

        (element.querySelector('a.skip-link') as HTMLElement).click();

        expect(document.activeElement).toBe(element.querySelector('main'));
      });

      it('has nothing an accessibility check can fault, shut or open', async () => {
        mediaQuery(false);
        const { harness, element } = await open('/administration/companies');
        await expectNoAxeViolations(element);

        button(element, 'Open menu').click();
        harness.detectChanges();
        await expectNoAxeViolations(element);
      });
    });

    describe('where the sidebar is', () => {
      it('is at the end of the window when the person says so, and that is what mirrors in a language read from right to left', async () => {
        theme().patch({ sidebar: { position: 'end' } });
        const { element } = await open();

        expect(shellOf(element).getAttribute('data-side')).toBe('end');
        expect(shellOf(element).getAttribute('data-layout')).toBe('expanded');
      });

      it('tells a rail which side it is on, so its tooltips and flyouts open towards the page', async () => {
        theme().patch({ sidebar: { state: 'collapsed', position: 'end' } });
        const { harness, element } = await open();
        harness.detectChanges();

        const placements = harness.fixture.debugElement.queryAll(By.directive(Tooltip)).map((found) => found.injector.get(Tooltip).placement());
        expect(placements.length).toBeGreaterThan(0);
        expect(new Set(placements)).toEqual(new Set(['start']));
        expect(shellOf(element).getAttribute('data-side')).toBe('end');
      });

      it('is the phone\'s drawer from the start on a phone, whatever was chosen: the phone layout wins', async () => {
        theme().patch({ sidebar: { state: 'collapsed', position: 'end' } });
        mediaQuery(true);
        const { element } = await open();

        expect(shellOf(element).getAttribute('data-layout')).toBe('drawer');
        expect(shellOf(element).getAttribute('data-side')).toBe('start');
        expect(menu(element).hasAttribute('data-rail')).toBe(false);
      });
    });

    describe('the top bar', () => {
      it('stays in view (fixed) or scrolls away with the page, as the person chose', async () => {
        const { harness, element } = await open();
        expect(shellOf(element).getAttribute('data-navbar')).toBe('fixed');

        theme().patch({ navbar: { position: 'scrolling' } });
        harness.detectChanges();

        expect(shellOf(element).getAttribute('data-navbar')).toBe('scrolling');
      });

      it('has its style and its height on the document, for the tokens that draw them', async () => {
        theme().patch({ navbar: { style: 'solid', height: 'tall' } });
        await open();

        expect(document.documentElement.getAttribute('data-navbar-style')).toBe('solid');
        expect(document.documentElement.getAttribute('data-navbar-height')).toBe('tall');
      });

      it('applies on a phone too: only the sidebar gives way to the phone layout', async () => {
        theme().patch({ navbar: { position: 'scrolling' } });
        mediaQuery(true);
        const { element } = await open();

        expect(shellOf(element).getAttribute('data-navbar')).toBe('scrolling');
      });
    });
  });

  describe('on a tablet or a phone', () => {
    it('keeps the menu out of reach until it is opened, then keeps the page out of reach until it is closed', async () => {
      mediaQuery(true);
      const { harness, element } = await open();
      const shell = element.querySelector('.shell') as HTMLElement;
      expect(shell.getAttribute('data-drawer')).toBeNull();
      expect(element.querySelector('.main')?.hasAttribute('inert')).toBe(false);

      button(element, 'Open menu').click();
      harness.detectChanges();

      expect(shell.getAttribute('data-drawer')).toBe('open');
      expect(element.querySelector('.main')?.hasAttribute('inert')).toBe(true);
      await vi.waitFor(() => {
        harness.detectChanges();
        expect((element.querySelector('.sidebar') as HTMLElement).contains(document.activeElement)).toBe(true);
      });

      element.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
      harness.detectChanges();

      expect(shell.getAttribute('data-drawer')).toBeNull();
      expect(element.querySelector('.main')?.hasAttribute('inert')).toBe(false);
    });

    it('closes the drawer on its own when the window is widened, so nothing is left unreachable', async () => {
      const query = mediaQuery(true);
      const { harness, element } = await open();
      button(element, 'Open menu').click();
      harness.detectChanges();

      query.set(false);
      harness.detectChanges();

      expect(element.querySelector('.main')?.hasAttribute('inert')).toBe(false);
      expect(element.querySelector('.shell')?.getAttribute('data-drawer')).toBeNull();
    });

    it('closes the drawer when a page is chosen', async () => {
      mediaQuery(true);
      const { harness, element } = await open();
      button(element, 'Open menu').click();
      harness.detectChanges();

      (menu(element).querySelector('a[href="/settings/theme"]') as HTMLElement).click();
      await vi.waitFor(() => {
        harness.detectChanges();
        expect(element.querySelector('.shell')?.getAttribute('data-drawer')).toBeNull();
      });
    });
  });

  it('moves focus to the page after going to another page, but not when only a record is opened over the same one', async () => {
    const { harness, element, router } = await open('/administration/companies');
    const main = element.querySelector('main') as HTMLElement;

    await router.navigateByUrl('/administration/companies?view=3');
    harness.detectChanges();
    await new Promise((resolve) => setTimeout(resolve));
    expect(document.activeElement).not.toBe(main);

    await router.navigateByUrl('/settings/theme');
    harness.detectChanges();
    await vi.waitFor(() => expect(document.activeElement).toBe(main));
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element } = await open('/administration/companies');

    await expectNoAxeViolations(element);
  });
});
