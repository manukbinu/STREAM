import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { ModalService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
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

  describe('the tabs demonstrations', () => {
    async function settle() {
      for (let round = 0; round < 8; round++) {
        TestBed.tick();
        await Promise.resolve();
      }
    }

    const tablist = (element: HTMLElement, name: string) => element.querySelector(`[role="tablist"][aria-label="${name}"]`) as HTMLElement;
    const tab = (element: HTMLElement, group: string, name: string) =>
      [...tablist(element, group).querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((candidate) => candidate.querySelector('.name')?.textContent?.trim() === name) as HTMLButtonElement;
    const chosen = (element: HTMLElement, group: string) =>
      tablist(element, group).querySelector('[aria-selected="true"] .name')?.textContent?.trim();

    it('shows a row of tabs with an icon, a badge, an error and one that is disabled', async () => {
      const { element } = await render();
      await settle();

      expect(chosen(element, 'Record sections')).toBe('Profile');
      expect(tab(element, 'Record sections', 'Access').querySelector('.badge')?.textContent).toBe('3');
      expect(tab(element, 'Record sections', 'Address').querySelector('.alert')).not.toBeNull();
      expect(tab(element, 'Record sections', 'History').disabled).toBe(true);
      expect(tab(element, 'Record sections', 'Profile').querySelector('.icon')).not.toBeNull();
    });

    it('chooses a tab with the buttons beside it, as the tabs hold their choice two ways, and says which have been shown', async () => {
      const { fixture, element, button } = await render();
      await settle();

      button('Choose Access').click();
      fixture.detectChanges();
      await settle();
      expect(chosen(element, 'Record sections')).toBe('Access');
      expect(button('Choose Access').getAttribute('aria-pressed')).toBe('true');

      tab(element, 'Record sections', 'Address').click();
      fixture.detectChanges();
      await settle();
      expect(element.textContent).toContain('Chosen: address.');
      expect(element.textContent).toContain('Shown for the first time, in order: profile, access, address.');
    });

    it('shows the first tab for a tab that is not there, and leaves the choice as it is', async () => {
      const { fixture, element, button } = await render();
      await settle();

      button('Choose a tab that is not there').click();
      fixture.detectChanges();
      await settle();

      expect(chosen(element, 'Record sections')).toBe('Profile');
      expect(element.textContent).toContain('Chosen: later.');
    });

    it('moves with the keys, and in a column with the other two', async () => {
      const { fixture, element } = await render();
      await settle();

      tab(element, 'Record sections', 'Profile').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true, cancelable: true }));
      fixture.detectChanges();
      await settle();
      expect(chosen(element, 'Record sections')).toBe('Address');

      tab(element, 'Sections, in a column', 'Profile').dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true, cancelable: true }));
      fixture.detectChanges();
      await settle();
      expect(chosen(element, 'Sections, in a column')).toBe('Address');
    });

    it('is as tall as its tallest panel, or only as the tab that is shown when the button says so', async () => {
      const { fixture, element, button } = await render();
      const height = () => element.querySelector('.panels[data-height]')?.getAttribute('data-height');
      expect(height()).toBe('tallest');

      button('Only as tall as the tab that is shown').click();
      fixture.detectChanges();
      expect(height()).toBe('shown');
    });

    it('makes a panel when its tab is first shown, and every one at once when the button says so', async () => {
      const { fixture, element, button } = await render();
      await settle();
      expect(element.textContent).toContain('Panels made: 1 of 3.');

      tab(element, 'Panels made when needed', 'Two').click();
      fixture.detectChanges();
      await settle();
      fixture.detectChanges();
      expect(element.textContent).toContain('Panels made: 2 of 3.');

      button('Make every panel at once').click();
      fixture.detectChanges();
      await settle();
      fixture.detectChanges();
      expect(element.textContent).toContain('Panels made: 3 of 3.');
    });

    it('has a row too wide for its room', async () => {
      const { element } = await render();

      expect(tablist(element, 'Many sections').querySelectorAll('[role="tab"]')).toHaveLength(10);
      expect(element.querySelector('.narrow-tabs')).not.toBeNull();
    });

    describe('in a record modal', () => {
      const overlay = () => document.querySelector('.cdk-overlay-container') as HTMLElement;

      beforeEach(() => {
        vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
        vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
      });

      afterEach(async () => {
        TestBed.inject(ModalService).closeAll();
        await settle();
        vi.restoreAllMocks();
      });

      it('opens an extra large one whose tabs do not move it, with the first field of the first tab focused', async () => {
        const { element, button } = await render();

        button('Open a record with tabs').click();
        await settle();

        expect(overlay().querySelector('.scrim')?.getAttribute('data-size')).toBe('xl');
        expect(overlay().querySelectorAll('[role="tab"]')).toHaveLength(3);
        expect(document.activeElement).toBe(overlay().querySelector('input'));

        (overlay().querySelectorAll<HTMLButtonElement>('[role="tab"]')[1]).click();
        await settle();
        expect(overlay().querySelector('.scrim')?.getAttribute('data-size')).toBe('xl');
        expect(element).toBeDefined();
      });

      it('shows that Address has something wrong in it, and takes the person there, when saved with the city empty', async () => {
        const { button } = await render();
        button('Open a record with tabs').click();
        await settle();
        const type = async (label: string, text: string) => {
          const field = [...overlay().querySelectorAll<HTMLLabelElement>('label')].find((candidate) => candidate.textContent?.trim().startsWith(label));
          const input = overlay().querySelector(`#${field?.htmlFor}`) as HTMLInputElement;
          input.value = text;
          input.dispatchEvent(new Event('input', { bubbles: true }));
          await settle();
        };
        await type('Company name', 'Northwind');
        await type('Code', 'NWT');

        const save = [...overlay().querySelectorAll<HTMLButtonElement>('.footer button')].find((candidate) => candidate.textContent?.trim() === 'Save') as HTMLButtonElement;
        save.click();
        await settle();

        const address = [...overlay().querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((candidate) => candidate.textContent?.includes('Address')) as HTMLButtonElement;
        expect(address.getAttribute('aria-selected')).toBe('true');
        expect(address.textContent).toContain('has errors');
        expect(overlay().querySelector('.erp-modal, erp-modal')).not.toBeNull();
      });
    });
  });

  it('has no accessibility violations', async () => {
    const { element } = await render();

    await expectNoAxeViolations(element);
  });
});
