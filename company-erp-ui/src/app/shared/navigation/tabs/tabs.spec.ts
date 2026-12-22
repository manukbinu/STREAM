import { Directionality } from '@angular/cdk/bidi';
import { Component, signal, viewChildren } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ModalService } from '../../modal/modal-service';
import { ModalSizing } from '../../modal/modal-sizing';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { Tab, TabContent } from './tab';
import { Tabs, type TabsHeight } from './tabs';
import type { TabsOrientation } from './tab-keys';

/** What a panel holds that has a life of its own: it counts how often it is made, and keeps what is typed into it. */
@Component({
  selector: 'erp-test-body',
  template: `<input class="typed" [attr.aria-label]="name()" [value]="text()" (input)="text.set($any($event.target).value)" />`,
})
class TestBody {
  static made = 0;
  readonly name = signal('Typed');
  readonly text = signal('');

  constructor() {
    TestBody.made++;
  }
}

@Component({
  imports: [Tabs, Tab, TabContent, TestBody],
  template: `
    <erp-tabs label="Record sections" [(selected)]="selected" [orientation]="orientation()" [eager]="eager()" [height]="height()">
      <erp-tab id="profile" label="Profile" icon="user" (firstShown)="shown.push('profile')">
        <ng-template erpTabContent><p class="body">Profile body</p></ng-template>
      </erp-tab>
      <erp-tab id="address" label="Address" [badge]="badge()" [error]="error()" (firstShown)="shown.push('address')">
        <ng-template erpTabContent>
          <p class="body">Address body</p>
          <erp-test-body />
        </ng-template>
      </erp-tab>
      <erp-tab id="access" label="Access" [disabled]="accessDisabled()" (firstShown)="shown.push('access')">
        <ng-template erpTabContent><p class="body">Access body</p></ng-template>
      </erp-tab>
      <erp-tab id="notes" label="Notes">
        <ng-template erpTabContent><p class="body">Notes body</p></ng-template>
      </erp-tab>
      @if (extra()) {
        <erp-tab id="late" label="Late">
          <ng-template erpTabContent><p class="body">Late body</p></ng-template>
        </erp-tab>
      }
    </erp-tabs>
  `,
})
class TabsHost {
  readonly selected = signal<string | null>(null);
  readonly orientation = signal<TabsOrientation>('horizontal');
  readonly eager = signal(false);
  readonly height = signal<TabsHeight>('tallest');
  readonly badge = signal<string | number | undefined>(undefined);
  readonly error = signal(false);
  readonly accessDisabled = signal(false);
  readonly extra = signal(false);
  readonly shown: string[] = [];
  readonly instances = viewChildren(Tab);
}

/** A record form with tabs, as a modal will hold it. */
@Component({
  imports: [Tabs, Tab, TabContent],
  template: `
    <erp-tabs label="Record sections">
      <erp-tab id="profile" label="Profile">
        <ng-template erpTabContent><input class="first" aria-label="Name" /></ng-template>
      </erp-tab>
      <erp-tab id="access" label="Access">
        <ng-template erpTabContent><input class="second" aria-label="Role" /></ng-template>
      </erp-tab>
    </erp-tabs>
  `,
})
class TabsInModal {}

/** Tabs that are made from data, as a list of them is: their ids and labels are bound, not written, and are set after the tabs are made. */
@Component({
  imports: [Tabs, Tab, TabContent],
  template: `
    <erp-tabs label="From data" [(selected)]="selected">
      @for (item of items(); track item.id) {
        <erp-tab [id]="item.id" [label]="item.label" [badge]="item.badge">
          <ng-template erpTabContent><p class="body">{{ item.label }} body</p></ng-template>
        </erp-tab>
      }
    </erp-tabs>
  `,
})
class TabsFromData {
  readonly selected = signal<string | null>(null);
  readonly items = signal<readonly { id: string; label: string; badge?: number }[]>([
    { id: 'a', label: 'Alpha' },
    { id: 'b', label: 'Beta', badge: 2 },
  ]);
}

@Component({
  imports: [Tabs, Tab, TabContent],
  providers: [ModalSizing],
  template: `<erp-tabs label="Sections"><erp-tab id="one" label="One"><ng-template erpTabContent>One</ng-template></erp-tab></erp-tabs>`,
})
class WithSizing {}

describe('Tabs', () => {
  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(TabsHost);
    fixture.detectChanges();
    await settle();
    return { fixture, host: fixture.componentInstance, element: fixture.nativeElement as HTMLElement };
  }

  const tablist = () => document.querySelector('[role="tablist"]') as HTMLElement;
  const tabs = () => [...document.querySelectorAll<HTMLButtonElement>('[role="tab"]')];
  const tab = (name: string) => tabs().find((candidate) => candidate.querySelector('.name')?.textContent?.trim() === name) as HTMLButtonElement;
  const panels = () => [...document.querySelectorAll<HTMLElement>('[role="tabpanel"]')];
  const selectedName = () => tabs().find((candidate) => candidate.getAttribute('aria-selected') === 'true')?.querySelector('.name')?.textContent?.trim();
  const press = (target: Element, key: string, init: KeyboardEventInit = {}) => {
    const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init });
    target.dispatchEvent(event);
    return event;
  };

  beforeEach(() => {
    TestBody.made = 0;
  });

  describe('the row and the panels', () => {
    it('is a tab list with a name, whose tabs are buttons named by their labels', async () => {
      await render();

      expect(tablist().getAttribute('aria-label')).toBe('Record sections');
      expect(tablist().getAttribute('aria-orientation')).toBe('horizontal');
      expect(tabs().map((candidate) => candidate.querySelector('.name')?.textContent?.trim())).toEqual(['Profile', 'Address', 'Access', 'Notes']);
      expect(tabs().every((candidate) => candidate.type === 'button')).toBe(true);
    });

    it('points each tab at its panel and each panel back at its tab, with ids of its own and not the ones the tabs were given', async () => {
      await render();

      for (const [index, candidate] of tabs().entries()) {
        const panel = panels()[index];
        expect(candidate.getAttribute('aria-controls')).toBe(panel.id);
        expect(panel.getAttribute('aria-labelledby')).toBe(candidate.id);
        expect(panel.getAttribute('role')).toBe('tabpanel');
      }
      expect(new Set([...tabs(), ...panels()].map((element) => element.id)).size).toBe(8);
      expect(document.getElementById('profile')).toBeNull();
      expect(document.querySelector('erp-tab')).toBeNull();
    });

    it('shows one tab at a time: the selected one is in the tab order and says so, the others are reached with the arrows', async () => {
      await render();

      expect(tabs().map((candidate) => candidate.getAttribute('aria-selected'))).toEqual(['true', 'false', 'false', 'false']);
      expect(tabs().map((candidate) => candidate.getAttribute('tabindex'))).toEqual(['0', '-1', '-1', '-1']);
    });

    it('makes what is not shown inert, so that it is not read and cannot be reached', async () => {
      const { host, fixture } = await render();
      host.eager.set(true);
      fixture.detectChanges();
      await settle();

      expect(panels().map((panel) => panel.hasAttribute('inert'))).toEqual([false, true, true, true]);
      expect(panels().map((panel) => panel.hasAttribute('data-selected'))).toEqual([true, false, false, false]);
    });

    it('keeps every panel in the page, in the same place, so that the group is as tall as the tallest and switching moves nothing', async () => {
      const { host, fixture } = await render();
      host.eager.set(true);
      fixture.detectChanges();
      await settle();

      const holder = document.querySelector('.panels') as HTMLElement;
      expect([...holder.children].map((child) => child.getAttribute('role'))).toEqual(['tabpanel', 'tabpanel', 'tabpanel', 'tabpanel']);
      tab('Notes').click();
      await settle();
      expect(holder.querySelectorAll('[role="tabpanel"]')).toHaveLength(4);
    });

    it('is as tall as the tab that is shown when it is asked to be, and still keeps every panel in the page, so that a wrong field in one is found', async () => {
      const { host, fixture } = await render();
      const holder = document.querySelector('.panels') as HTMLElement;
      expect(holder.dataset['height']).toBe('tallest');

      host.eager.set(true);
      host.height.set('shown');
      fixture.detectChanges();
      await settle();
      const heights = () => panels().map((panel) => getComputedStyle(panel).height === '0px');
      expect(heights()).toEqual([false, true, true, true]);
      expect(panels().map((panel) => panel.querySelector('.body')?.textContent)).toEqual(['Profile body', 'Address body', 'Access body', 'Notes body']);

      tab('Notes').click();
      await settle();
      expect(heights()).toEqual([true, true, true, false]);
      await expectNoAxeViolations(fixture.nativeElement);
    });

    it('has no row or panels, and says nothing, when there are no tabs', async () => {
      @Component({ imports: [Tabs], template: `<erp-tabs label="Nothing" />` })
      class Empty {}
      const fixture = TestBed.createComponent(Empty);
      fixture.detectChanges();
      await settle();

      expect(tabs()).toHaveLength(0);
      expect(panels()).toHaveLength(0);
    });
  });

  describe('which tab is shown', () => {
    it('shows the first when nothing is chosen, and says so to whoever holds the choice', async () => {
      const { host } = await render();

      expect(selectedName()).toBe('Profile');
      expect(host.selected()).toBe('profile');
    });

    it('shows the one that is chosen, and follows the choice as it changes', async () => {
      const { host, fixture } = await render();
      host.selected.set('notes');
      fixture.detectChanges();
      await settle();
      expect(selectedName()).toBe('Notes');

      host.selected.set('address');
      fixture.detectChanges();
      await settle();
      expect(selectedName()).toBe('Address');
    });

    it('shows the first tab for an id that no tab has, leaves the choice as it was, and shows the tab when it arrives', async () => {
      const { host, fixture } = await render();
      host.selected.set('late');
      fixture.detectChanges();
      await settle();

      expect(selectedName()).toBe('Profile');
      expect(host.selected()).toBe('late');

      host.extra.set(true);
      fixture.detectChanges();
      await settle();

      expect(selectedName()).toBe('Late');
      expect(panels().find((panel) => panel.hasAttribute('data-selected'))?.textContent).toContain('Late body');
    });

    it('passes over a tab that is disabled, at the start and when it is the one that was asked for', async () => {
      const { host, fixture } = await render();
      host.accessDisabled.set(true);
      host.selected.set('access');
      fixture.detectChanges();
      await settle();

      expect(selectedName()).toBe('Profile');
      expect(tab('Access').disabled).toBe(true);
    });

    it('works with tabs that are made from data, whose ids are bound and not written, and follows the list as it changes', async () => {
      const fixture = TestBed.createComponent(TabsFromData);
      fixture.detectChanges();
      await settle();

      expect(selectedName()).toBe('Alpha');
      expect(fixture.componentInstance.selected()).toBe('a');
      expect(panels()[0].textContent).toContain('Alpha body');

      fixture.componentInstance.items.update((items) => [...items, { id: 'c', label: 'Gamma' }]);
      fixture.detectChanges();
      await settle();
      expect(tabs().map((candidate) => candidate.querySelector('.name')?.textContent?.trim())).toEqual(['Alpha', 'Beta', 'Gamma']);

      tab('Gamma').click();
      await settle();
      expect(fixture.componentInstance.selected()).toBe('c');

      fixture.componentInstance.items.set([{ id: 'a', label: 'Alpha' }]);
      fixture.detectChanges();
      await settle();
      expect(selectedName()).toBe('Alpha');
    });

    it('chooses a tab that is pressed, and tells whoever holds the choice', async () => {
      const { host, fixture } = await render();

      tab('Address').click();
      fixture.detectChanges();
      await settle();

      expect(host.selected()).toBe('address');
      expect(selectedName()).toBe('Address');
      expect(tabs().map((candidate) => candidate.getAttribute('tabindex'))).toEqual(['-1', '0', '-1', '-1']);
    });

    it('does not choose a tab that is disabled', async () => {
      const { host, fixture } = await render();
      host.accessDisabled.set(true);
      fixture.detectChanges();

      tab('Access').click();
      await settle();

      expect(host.selected()).toBe('profile');
    });
  });

  describe('what the panels hold', () => {
    it('makes only the panel that is shown, and the others when their tabs are first chosen', async () => {
      await render();

      expect(panels().map((panel) => panel.querySelector('.body')?.textContent ?? null)).toEqual(['Profile body', null, null, null]);
      expect(TestBody.made).toBe(0);

      tab('Address').click();
      await settle();

      expect(panels().map((panel) => panel.querySelector('.body')?.textContent ?? null)).toEqual(['Profile body', 'Address body', null, null]);
      expect(TestBody.made).toBe(1);
    });

    it('keeps a panel from then on, so that what was typed in it is still there when the tab comes back', async () => {
      await render();
      tab('Address').click();
      await settle();
      const typed = document.querySelector('.typed') as HTMLInputElement;
      typed.value = 'half a sentence';
      typed.dispatchEvent(new Event('input', { bubbles: true }));
      await settle();

      tab('Notes').click();
      await settle();
      tab('Address').click();
      await settle();

      expect(TestBody.made).toBe(1);
      expect(document.querySelector('.typed')).toBe(typed);
      expect((document.querySelector('.typed') as HTMLInputElement).value).toBe('half a sentence');
    });

    it('makes every panel at once with `eager`', async () => {
      const { host, fixture } = await render();
      host.eager.set(true);
      fixture.detectChanges();
      await settle();

      expect(panels().map((panel) => panel.querySelector('.body')?.textContent)).toEqual(['Profile body', 'Address body', 'Access body', 'Notes body']);
      expect(TestBody.made).toBe(1);
    });

    it('says when a tab is shown for the first time, once, so that it can load its data then', async () => {
      const { host } = await render();
      expect(host.shown).toEqual(['profile']);

      tab('Address').click();
      await settle();
      tab('Profile').click();
      await settle();
      tab('Address').click();
      await settle();
      tab('Access').click();
      await settle();

      expect(host.shown).toEqual(['profile', 'address', 'access']);
    });

    it('does not count a tab as shown just because its panel was made early', async () => {
      const { host, fixture } = await render();
      host.eager.set(true);
      fixture.detectChanges();
      await settle();

      expect(host.shown).toEqual(['profile']);
    });

    it('tells a tab it has been visited', async () => {
      const { host } = await render();
      expect(host.instances().map((instance) => instance.visited())).toEqual([true, false, false, false]);

      tab('Notes').click();
      await settle();

      expect(host.instances().map((instance) => instance.visited())).toEqual([true, false, false, true]);
    });
  });

  describe('the keyboard', () => {
    it('goes to the next tab with the right arrow, shows it and moves the focus there, and goes round the end', async () => {
      const { host } = await render();
      tab('Profile').focus();

      const event = press(tab('Profile'), 'ArrowRight');
      await settle();
      expect(event.defaultPrevented).toBe(true);
      expect(selectedName()).toBe('Address');
      expect(document.activeElement).toBe(tab('Address'));
      expect(host.selected()).toBe('address');

      press(tab('Address'), 'ArrowRight');
      press(tab('Access'), 'ArrowRight');
      await settle();
      expect(selectedName()).toBe('Notes');

      press(tab('Notes'), 'ArrowRight');
      await settle();
      expect(selectedName()).toBe('Profile');
      expect(document.activeElement).toBe(tab('Profile'));
    });

    it('goes back with the left arrow, round the start, and to the ends with Home and End', async () => {
      await render();

      press(tab('Profile'), 'ArrowLeft');
      await settle();
      expect(selectedName()).toBe('Notes');

      press(tab('Notes'), 'Home');
      await settle();
      expect(selectedName()).toBe('Profile');

      press(tab('Profile'), 'End');
      await settle();
      expect(selectedName()).toBe('Notes');
      expect(document.activeElement).toBe(tab('Notes'));
    });

    it('passes over a tab that is disabled', async () => {
      const { host, fixture } = await render();
      host.accessDisabled.set(true);
      host.selected.set('address');
      fixture.detectChanges();
      await settle();

      press(tab('Address'), 'ArrowRight');
      await settle();

      expect(selectedName()).toBe('Notes');
    });

    it('leaves the arrows across the row, the Tab key and keys with a modifier alone', async () => {
      await render();

      expect(press(tab('Profile'), 'ArrowDown').defaultPrevented).toBe(false);
      expect(press(tab('Profile'), 'ArrowUp').defaultPrevented).toBe(false);
      expect(press(tab('Profile'), 'Tab').defaultPrevented).toBe(false);
      expect(press(tab('Profile'), 'ArrowRight', { altKey: true }).defaultPrevented).toBe(false);
      expect(press(tab('Profile'), 'ArrowRight', { ctrlKey: true }).defaultPrevented).toBe(false);
      expect(selectedName()).toBe('Profile');
    });

    it('moves with the up and down arrows in a column, and leaves the other two alone', async () => {
      const { host, fixture } = await render();
      host.orientation.set('vertical');
      fixture.detectChanges();
      await settle();
      expect(tablist().getAttribute('aria-orientation')).toBe('vertical');

      expect(press(tab('Profile'), 'ArrowRight').defaultPrevented).toBe(false);
      press(tab('Profile'), 'ArrowDown');
      await settle();
      expect(selectedName()).toBe('Address');

      press(tab('Address'), 'ArrowUp');
      press(tab('Profile'), 'ArrowUp');
      await settle();
      expect(selectedName()).toBe('Notes');
    });

    it('swaps the left and right arrows in a language written right to left', async () => {
      TestBed.configureTestingModule({ providers: [{ provide: Directionality, useValue: { value: 'rtl', change: { subscribe: () => undefined } } }] });
      await render();

      press(tab('Profile'), 'ArrowLeft');
      await settle();

      expect(selectedName()).toBe('Address');
    });
  });

  describe('a badge and an error', () => {
    it('puts a badge after the label, where a screen reader reads it with the name, and has none when there is nothing to say', async () => {
      const { host, fixture } = await render();
      expect(tab('Address').querySelector('.badge')).toBeNull();

      host.badge.set(3);
      fixture.detectChanges();
      expect(tab('Address').querySelector('.badge')?.textContent).toBe('3');
      expect(tab('Address').textContent?.replace(/\s+/g, ' ').trim()).toContain('Address 3');

      host.badge.set(0);
      fixture.detectChanges();
      expect(tab('Address').querySelector('.badge')?.textContent).toBe('0');

      host.badge.set('');
      fixture.detectChanges();
      expect(tab('Address').querySelector('.badge')).toBeNull();
    });

    it('says that something is wrong with an icon, and in words for a screen reader, so that it is never colour alone', async () => {
      const { host, fixture } = await render();
      expect(tab('Address').querySelector('.alert')).toBeNull();

      host.error.set(true);
      fixture.detectChanges();

      expect(tab('Address').querySelector('.alert')).not.toBeNull();
      expect(tab('Address').querySelector('.sr')?.textContent).toBe(DEFAULT_UI_TEXT.tabError);
      expect(tab('Address').hasAttribute('data-error')).toBe(true);
    });

    it('shows the icon of a tab', async () => {
      await render();

      expect(tab('Profile').querySelector('.icon')).not.toBeNull();
      expect(tab('Address').querySelector('.icon')).toBeNull();
    });

    it('draws the label a second time, hidden, in the heavier weight, so that choosing a tab does not widen it', async () => {
      await render();

      expect((tab('Profile').querySelector('.name') as HTMLElement).dataset['label']).toBe('Profile');
    });
  });

  describe('a row that is wider than its room', () => {
    /** There is no layout in jsdom: say how wide the row is and how far it has been scrolled. */
    function layout(list: HTMLElement, room: number, content: number, scrolled = 0) {
      Object.defineProperty(list, 'clientWidth', { configurable: true, value: room });
      Object.defineProperty(list, 'scrollWidth', { configurable: true, value: content });
      Object.defineProperty(list, 'scrollLeft', { configurable: true, writable: true, value: scrolled });
    }

    it('shows a button at the end that has more, which is for the pointer: it is not a stop in the tab order and is not read', async () => {
      await render();
      expect(document.querySelectorAll('.scroll')).toHaveLength(0);

      layout(tablist(), 200, 500);
      tablist().dispatchEvent(new Event('scroll'));
      await settle();

      const buttons = [...document.querySelectorAll<HTMLButtonElement>('.scroll')];
      expect(buttons).toHaveLength(1);
      expect(buttons[0].getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.tabsScrollEnd);
      expect(buttons[0].getAttribute('tabindex')).toBe('-1');
      expect(buttons[0].getAttribute('aria-hidden')).toBe('true');
    });

    it('shows the one at the start too once it has been scrolled, and none at the end when it has gone all the way', async () => {
      await render();
      layout(tablist(), 200, 500, 150);
      tablist().dispatchEvent(new Event('scroll'));
      await settle();
      expect([...document.querySelectorAll('.scroll')].map((button) => button.getAttribute('aria-label'))).toEqual([DEFAULT_UI_TEXT.tabsScrollStart, DEFAULT_UI_TEXT.tabsScrollEnd]);

      layout(tablist(), 200, 500, 300);
      tablist().dispatchEvent(new Event('scroll'));
      await settle();
      expect([...document.querySelectorAll('.scroll')].map((button) => button.getAttribute('aria-label'))).toEqual([DEFAULT_UI_TEXT.tabsScrollStart]);
    });

    it('scrolls the row a good part of its width when the button is pressed', async () => {
      await render();
      const scrollBy = vi.fn();
      Object.defineProperty(tablist(), 'scrollBy', { configurable: true, value: scrollBy });
      layout(tablist(), 200, 500);
      tablist().dispatchEvent(new Event('scroll'));
      await settle();

      (document.querySelector('.scroll') as HTMLButtonElement).click();

      expect(scrollBy).toHaveBeenCalledWith(expect.objectContaining({ left: 160 }));
    });

    it('has no buttons when everything fits, and none for a column', async () => {
      const { host, fixture } = await render();
      layout(tablist(), 500, 500);
      tablist().dispatchEvent(new Event('scroll'));
      await settle();
      expect(document.querySelectorAll('.scroll')).toHaveLength(0);

      host.orientation.set('vertical');
      fixture.detectChanges();
      layout(tablist(), 200, 500);
      tablist().dispatchEvent(new Event('scroll'));
      await settle();
      expect(document.querySelectorAll('.scroll')).toHaveLength(0);
    });

    it('brings the tab that is shown into view, and moves nothing when it already is', async () => {
      const { host, fixture } = await render();
      layout(tablist(), 200, 500, 0);
      const rects = new Map<Element, Partial<DOMRect>>();
      vi.spyOn(Element.prototype, 'getBoundingClientRect').mockImplementation(function (this: Element) {
        return { left: 0, right: 0, top: 0, bottom: 0, ...rects.get(this) } as DOMRect;
      });
      rects.set(tablist(), { left: 0, right: 200 });
      rects.set(tab('Notes'), { left: 400, right: 480 });

      host.selected.set('notes');
      fixture.detectChanges();
      await settle();
      expect(tablist().scrollLeft).toBe(280);

      rects.set(tab('Notes'), { left: 100, right: 180 });
      host.selected.set('profile');
      fixture.detectChanges();
      await settle();
      host.selected.set('notes');
      fixture.detectChanges();
      await settle();
      expect(tablist().scrollLeft).toBe(280);
      vi.restoreAllMocks();
    });
  });

  describe('in a modal', () => {
    let modals: ModalService;

    beforeEach(() => {
      vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
      vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
      modals = TestBed.inject(ModalService);
    });

    afterEach(async () => {
      modals.closeAll();
      await settle();
      vi.restoreAllMocks();
    });

    it('asks for an extra large one, because a tab group is, and a form in a panel that is not made yet could not say so', async () => {
      const ref = modals.open(TabsInModal, { title: 'Record' });
      await settle();

      expect(ref.size()).toBe('xl');
    });

    it('does not override the size the modal was opened with', async () => {
      const ref = modals.open(TabsInModal, { title: 'Record', size: 'md' });
      await settle();

      expect(ref.size()).toBe('md');
    });

    it('puts the focus in the first field of the tab that is shown, which is made with the modal and not a moment after it', async () => {
      modals.open(TabsInModal, { title: 'Record' });
      await settle();

      expect(document.activeElement).toBe(document.querySelector('.cdk-overlay-container .first'));
    });

    it('keeps the modal where it is when another tab is chosen', async () => {
      const ref = modals.open(TabsInModal, { title: 'Record' });
      await settle();

      (document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container [role="tab"]')[1]).click();
      await settle();

      expect(ref.size()).toBe('xl');
      expect(document.querySelectorAll('.cdk-overlay-container erp-modal')).toHaveLength(1);
      expect(document.querySelector('.cdk-overlay-container .second')).not.toBeNull();
    });

    it('stops asking when it goes', async () => {
      const fixture = TestBed.createComponent(WithSizing);
      fixture.detectChanges();
      await settle();
      const sizing = fixture.debugElement.injector.get(ModalSizing);
      expect(sizing.resolved()).toBe('xl');

      fixture.destroy();

      expect(sizing.resolved()).toBe('sm');
    });
  });

  describe('accessibility', () => {
    it.each<[string, (host: TabsHost) => void]>([
      ['a row of tabs', () => undefined],
      ['with a badge, an error and a tab that is disabled', (host) => (host.badge.set(2), host.error.set(true), host.accessDisabled.set(true))],
      ['with every panel made', (host) => host.eager.set(true)],
      ['as a column', (host) => host.orientation.set('vertical')],
      ['with the last tab shown', (host) => host.selected.set('notes')],
    ])('has no axe violations: %s', async (_, arrange) => {
      const { fixture, host } = await render();
      arrange(host);
      fixture.detectChanges();
      await settle();

      await expectNoAxeViolations(document.body);
    });

    it('has no axe violations when the row scrolls', async () => {
      const { fixture } = await render();
      Object.defineProperty(tablist(), 'clientWidth', { configurable: true, value: 200 });
      Object.defineProperty(tablist(), 'scrollWidth', { configurable: true, value: 500 });
      Object.defineProperty(tablist(), 'scrollLeft', { configurable: true, writable: true, value: 100 });
      tablist().dispatchEvent(new Event('scroll'));
      fixture.detectChanges();
      await settle();

      expect(document.querySelectorAll('.scroll')).toHaveLength(2);
      await expectNoAxeViolations(document.body);
    });

    it('has no axe violations in a modal', async () => {
      vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
      vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
      const modals = TestBed.inject(ModalService);
      modals.open(TabsInModal, { title: 'Record' });
      await settle();

      await expectNoAxeViolations(document.body);

      modals.closeAll();
      await settle();
      vi.restoreAllMocks();
    });
  });
});
