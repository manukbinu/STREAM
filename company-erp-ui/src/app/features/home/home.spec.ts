import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService, NavigationService, type NavigationNode } from '@erp/core';
import { expectNoAxeViolations } from '../../../testing/axe';
import { headingText, textOf } from '../../../testing/dom';
import { HomePage } from './home';

const node = (code: string, name: string, kind: NavigationNode['kind'], route: string | null = null, items: NavigationNode[] = []): NavigationNode => ({
  code,
  name,
  kind,
  icon: null,
  route,
  items,
});

describe('HomePage', () => {
  const modules = signal<readonly NavigationNode[]>([]);
  const status = signal<'idle' | 'loading' | 'ready' | 'error'>('ready');

  beforeEach(() => {
    modules.set([]);
    status.set('ready');
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { user: () => ({ displayName: 'Ada Lovelace' }) } },
        { provide: NavigationService, useValue: { modules, status } },
      ],
    });
  });

  function render() {
    const fixture = TestBed.createComponent(HomePage);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('greets the person by their first name', () => {
    expect(headingText(render())).toBe('Welcome, Ada');
  });

  it('says there is nothing to open yet when the only things in the menu are the person\'s own settings', async () => {
    modules.set([node('settings', 'Settings', 'module', null, [node('settings.theme', 'Theme', 'menu', '/settings/theme')])]);
    const element = render();

    expect(textOf(element)).toContain('You do not have access to any area yet');
    await expectNoAxeViolations(element);
  });

  it('lists what the person may open, by area, leaving their own settings out', async () => {
    modules.set([
      node('administration', 'Administration', 'module', null, [
        node('administration.basic', 'Basic', 'section', null, [
          node('administration.basic.companies', 'Companies', 'menu', '/administration/companies'),
          node('administration.basic.users', 'Users', 'menu', null, [node('administration.basic.users.user', 'User', 'page', '/administration/users')]),
        ]),
      ]),
      node('settings', 'Settings', 'module', null, [node('settings.theme', 'Theme', 'menu', '/settings/theme')]),
    ]);
    const element = render();

    expect(textOf(element)).toContain('Administration');
    expect([...element.querySelectorAll('a')].map((link) => [textOf(link), link.getAttribute('href')])).toEqual([
      ['Companies', '/administration/companies'],
      ['Users', '/administration/users'],
    ]);
    expect(textOf(element)).not.toContain('Theme');
    await expectNoAxeViolations(element);
  });

  it('does not claim the person has no access while the menu is still loading', () => {
    status.set('loading');

    expect(textOf(render())).not.toContain('You do not have access');
  });
});
