import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { KitNavigationSection } from './navigation-section';

describe('KitNavigationSection', () => {
  async function render() {
    const fixture = TestBed.createComponent(KitNavigationSection);
    fixture.detectChanges();
    await fixture.whenStable(); // the kit puts its listener on the page once it has been drawn
    const element = fixture.nativeElement as HTMLElement;
    const all = (selector: string) => [...element.querySelectorAll<HTMLElement>(selector)];
    const menu = (name: string) => element.querySelector(`nav[aria-label="${name}"]`) as HTMLElement;
    const link = (container: HTMLElement, text: string) => [...container.querySelectorAll<HTMLAnchorElement>('a')].find((found) => found.textContent?.trim() === text) as HTMLAnchorElement;
    const button = (text: string) => all('button').find((found) => found.textContent?.trim() === text) as HTMLButtonElement;
    return { fixture, element, all, menu, link, button, current: (container: HTMLElement) => container.querySelector('[aria-current="page"]')?.textContent?.trim() };
  }

  it('shows the menu three times, in comfortable, compact and dark, each as a landmark with a name of its own', async () => {
    const { all } = await render();

    const names = all('nav').map((nav) => nav.getAttribute('aria-label'));
    expect(names).toContain('Main menu, comfortable');
    expect(names).toContain('Main menu, compact');
    expect(names).toContain('Main menu, dark');
    expect(new Set(names).size).toBe(names.length);
  });

  it('shows the same current page in all of them, to begin with', async () => {
    const { menu, current } = await render();

    for (const name of ['comfortable', 'compact', 'dark']) {
      expect(current(menu(`Main menu, ${name}`))).toBe('User access');
    }
  });

  it('puts the compact one in a region of its own density, and the dark one in its own theme', async () => {
    const { menu } = await render();

    expect(menu('Main menu, compact').closest('[data-density]')?.getAttribute('data-density')).toBe('compact');
    expect(menu('Main menu, dark').closest('[data-theme]')?.getAttribute('data-theme')).toBe('dark');
  });

  it('shows the entries the library cannot draw as described, without an error', async () => {
    const { menu } = await render();
    const awkward = menu('Main menu, awkward entries');

    expect(awkward.querySelectorAll('a')).toHaveLength(4);
    expect(awkward.querySelectorAll('.mark')).toHaveLength(2);
    expect(awkward.querySelector('[aria-current]')).toBeNull();
  });

  describe('a click on a link', () => {
    it('does not leave the page, because the pages it points to do not exist yet', async () => {
      const { menu, link } = await render();
      const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl');

      link(menu('Main menu, comfortable'), 'Companies').click();

      expect(navigate).not.toHaveBeenCalled();
    });

    it('moves the current page in every menu, instead, and says what was followed', async () => {
      const { fixture, element, menu, link, current } = await render();

      link(menu('Main menu, comfortable'), 'Companies').click();
      fixture.detectChanges();

      for (const name of ['comfortable', 'compact', 'dark']) {
        expect(current(menu(`Main menu, ${name}`))).toBe('Companies');
      }
      expect(element.textContent).toContain('Followed the link "Companies" to /administration/companies.');
    });

    it('does not leave the page when it is a step of a breadcrumb either, and does not move the menus', async () => {
      const { fixture, element, menu, current } = await render();
      const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl');
      const crumb = [...element.querySelectorAll<HTMLAnchorElement>('erp-breadcrumb a')].find((found) => found.textContent?.trim() === 'Users') as HTMLAnchorElement;

      crumb.click();
      fixture.detectChanges();

      expect(navigate).not.toHaveBeenCalled();
      expect(current(menu('Main menu, comfortable'))).toBe('User access');
      expect(element.textContent).toContain('Followed the link "Users" to /administration/users.');
    });
  });

  it('moves the current page with the buttons above the menus, and takes it away with "No page"', async () => {
    const { fixture, menu, button, current } = await render();

    button('Typography').click();
    fixture.detectChanges();
    expect(current(menu('Main menu, comfortable'))).toBe('Typography');
    expect(button('Typography').getAttribute('aria-pressed')).toBe('true');

    button('No page').click();
    fixture.detectChanges();
    expect(current(menu('Main menu, comfortable'))).toBeUndefined();
  });

  it('says which action was pressed', async () => {
    const { fixture, element, menu } = await render();
    const logout = [...menu('Main menu, comfortable').querySelectorAll<HTMLButtonElement>('button')].find((found) => found.textContent?.trim() === 'Logout') as HTMLButtonElement;

    logout.click();
    fixture.detectChanges();

    expect(element.textContent).toContain('Pressed the action "Logout".');
  });

  it('takes its listener off the page when it goes', async () => {
    const { fixture, menu, link } = await render();
    const anchor = link(menu('Main menu, comfortable'), 'Companies');
    const reached = vi.fn((event: Event) => event.preventDefault()); // the browser would follow the link; jsdom cannot
    anchor.addEventListener('click', reached);

    fixture.destroy();
    anchor.click();

    // If the kit's listener were still there, it would have stopped the click on its way down to the link.
    expect(reached).toHaveBeenCalledTimes(1);
  });

  it('has no accessibility violations', async () => {
    const { element } = await render();

    await expectNoAxeViolations(element);
  });
});
