import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { NotificationService, PERMISSION_CHECKER } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, headingText, textOf, typeInto } from '../../../../testing/dom';
import { APPEARANCE_URL, appearanceHarness, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { SETTINGS_PERMISSIONS } from '../settings-permissions';
import { OrganizationDefaultsPage } from './organization-defaults';

const DEFAULTS = '/api/v1/settings/organization-defaults';
const THEMES = '/api/v1/settings/themes';

describe('OrganizationDefaultsPage', () => {
  const granted = new Set<string>();
  let harness: ReturnType<typeof appearanceHarness>;

  beforeEach(() => {
    harness = appearanceHarness();
    granted.clear();
    granted.add(SETTINGS_PERMISSIONS.organizationDefaults.view);
    granted.add(SETTINGS_PERMISSIONS.organizationDefaults.edit);
    TestBed.configureTestingModule({ providers: [...harness.providers, { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => granted.has(code) } }] });
  });

  afterEach(() => {
    document.querySelectorAll('.cdk-overlay-container > *').forEach((element) => element.remove());
    harness.ready.set(false);
    TestBed.inject(HttpTestingController).verify();
    clearAppearanceFromPage();
  });

  const http = () => TestBed.inject(HttpTestingController);
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);

  /** Opens the screen and answers what the server holds. */
  async function render(held: Record<string, { value: string | null; locked: boolean }> = {}) {
    const sync = await harness.signIn();
    const fixture = TestBed.createComponent(OrganizationDefaultsPage);
    fixture.detectChanges();
    http().expectOne(DEFAULTS).flush({ settings: held });
    const element = fixture.nativeElement as HTMLElement;
    const refresh = async () => {
      fixture.detectChanges();
      await settle();
    };
    // The tabs make their first panel once the page has been drawn, so what is in it arrives a little after the data does.
    await vi.waitFor(async () => {
      await refresh();
      expect(element.querySelector('[role="heading"][aria-level="2"]')).not.toBeNull();
    });
    return { sync, fixture, element, refresh, page: fixture.componentInstance };
  }

  const row = (element: HTMLElement, setting: string) => element.querySelector(`[role="group"][aria-label="${setting}"]`) as HTMLElement;
  const choose = async (element: HTMLElement, refresh: () => Promise<void>, setting: string, name: string) => {
    [...row(element, setting).querySelectorAll<HTMLButtonElement>('[role="radio"]')].find((option) => option.textContent?.trim() === name)?.click();
    await refresh();
  };
  const lock = async (element: HTMLElement, refresh: () => Promise<void>, setting: string) => {
    (row(element, setting).querySelector('erp-checkbox input') as HTMLInputElement).click();
    await refresh();
  };
  const chosen = (element: HTMLElement, setting: string) =>
    [...row(element, setting).querySelectorAll('[role="radio"][aria-checked="true"]')].map((option) => option.textContent?.trim());
  const nextSave = () => vi.waitFor(() => http().expectOne({ method: 'PUT', url: DEFAULTS }));
  /** What a successful save is followed by: the person who saved asks again what applies to them. */
  const askedAgain = async (applies: Record<string, unknown> = {}) => {
    await vi.waitFor(() => http().expectOne(APPEARANCE_URL).flush({ values: {}, defaults: {}, locked: [], own: {}, ...applies }));
    await settle();
  };

  describe('opening', () => {
    it('shows that it is loading, and then every setting grouped as the menus are, each with its default and its lock', async () => {
      const sync = await harness.signIn();
      const fixture = TestBed.createComponent(OrganizationDefaultsPage);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;
      expect(element.querySelector('[aria-busy="true"]')).not.toBeNull();
      expect(textOf(element)).toContain('Loading the organization defaults');

      http().expectOne(DEFAULTS).flush({ settings: { 'layout.radius': { value: 'round', locked: true }, 'navbar.height': { value: 'tall', locked: false } } });
      await vi.waitFor(() => {
        fixture.detectChanges();
        expect(element.querySelector('[role="heading"][aria-level="2"]')).not.toBeNull();
      });

      expect(headingText(element)).toBe('Organization defaults');
      expect([...element.querySelectorAll('[role="heading"][aria-level="2"]')].map((heading) => heading.textContent?.trim())).toEqual(['What people cannot change', 'Theme', 'Colours', 'Typography', 'Navbar', 'Sidebar', 'Layout']);
      expect(element.querySelectorAll('[role="group"][aria-label]')).toHaveLength(25);
      expect(chosen(element, 'Corners')).toEqual(['Round']);
      expect(chosen(element, 'Height')).toEqual(['Tall']);
      expect(chosen(element, 'Cards')).toEqual([]);
      expect((row(element, 'Corners').querySelector('erp-checkbox input') as HTMLInputElement).checked).toBe(true);
      expect((row(element, 'Height').querySelector('erp-checkbox input') as HTMLInputElement).checked).toBe(false);
      expect(sync).toBeTruthy();
    });

    it('says why it could not be loaded, and tries again', async () => {
      await harness.signIn();
      const fixture = TestBed.createComponent(OrganizationDefaultsPage);
      fixture.detectChanges();
      http().expectOne(DEFAULTS).flush({ status: 503, code: 'service_unavailable', detail: 'The service is unavailable.' }, { status: 503, statusText: 'Unavailable' });
      await settle();
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;

      expect(textOf(element)).toContain('The organization defaults could not be loaded');
      expect(textOf(element)).toContain('The service is unavailable.');

      buttonByName(element, 'Try again').click();
      http().expectOne(DEFAULTS).flush({ settings: {} });
      await vi.waitFor(() => {
        fixture.detectChanges();
        expect(row(element, 'Corners')).not.toBeNull();
      });
    });

    it('offers no lock for the text size and the effects level, and says why, and gives them a default like the rest', async () => {
      const { element, refresh } = await render();

      for (const setting of ['Text size', 'Visual effects']) {
        expect(row(element, setting).querySelector('erp-checkbox')).toBeNull();
        expect(textOf(row(element, setting))).toContain('Cannot be locked');
      }
      expect(row(element, 'Corners').querySelector('erp-checkbox')).not.toBeNull();

      await choose(element, refresh, 'Text size', 'Large');
      expect(chosen(element, 'Text size')).toEqual(['Large']);
    });

    it('says nothing is locked, when nothing is', async () => {
      const { element } = await render();

      expect(textOf(element)).toContain('Nothing is locked.');
      expect(element.querySelector('[aria-label="Locked settings"]')).toBeNull();
      expect(element.querySelector('[role="tablist"]')?.textContent).not.toContain('locked');
    });
  });

  describe('what is locked', () => {
    it('is listed at the top as it changes, with a count on the tab', async () => {
      const { element, refresh } = await render({ 'appearance.mode': { value: 'dark', locked: true } });
      const locked = () => [...element.querySelectorAll('[aria-label="Locked settings"] li')].map((item) => item.textContent?.trim());
      expect(locked()).toEqual(['Colour theme']);
      expect(textOf(element.querySelector('[role="tablist"]') as HTMLElement)).toContain('1 locked');

      await lock(element, refresh, 'Corners');
      await lock(element, refresh, 'Colour theme');

      expect(locked()).toEqual(['Corners']);
      expect(textOf(element.querySelector('[role="tablist"]') as HTMLElement)).toContain('1 locked');
    });

    it('says whether a setting has a default and whether it is locked, under it', async () => {
      const { element, refresh } = await render({ 'layout.radius': { value: 'round', locked: true }, 'navbar.height': { value: 'tall', locked: false }, 'navbar.style': { value: null, locked: true } });

      expect(textOf(row(element, 'Corners'))).toContain('Everybody has this, and nobody can change it.');
      expect(textOf(row(element, 'Height'))).toContain('People start with this, until they choose something of their own.');
      expect(textOf(row(element, 'Icons'))).toContain("No default: people start with the application's own.");
      await choose(element, refresh, 'Icons', 'Large');
      expect(textOf(row(element, 'Icons'))).toContain('People start with this');
    });
  });

  describe('saving', () => {
    it('says everything is saved when nothing has changed, and has nothing to save', async () => {
      const { element } = await render({ 'layout.radius': { value: 'round', locked: false } });

      expect(textOf(element)).toContain('Everything you see here is saved.');
      expect(buttonByName(element, 'Save').disabled).toBe(true);
      expect(buttonByName(element, 'Discard changes').disabled).toBe(true);
    });

    it('sends everything the organization says at once, and nothing about what it says nothing about, and says it was saved', async () => {
      const { element, refresh } = await render({ 'navbar.height': { value: 'tall', locked: false } });

      await choose(element, refresh, 'Corners', 'Round');
      await lock(element, refresh, 'Corners');
      await lock(element, refresh, 'Icons');
      expect(textOf(element)).toContain('You have changes that are not saved yet.');

      buttonByName(element, 'Save').click();
      const request = await nextSave();

      expect(request.request.body).toEqual({
        settings: {
          'layout.radius': { value: 'round', locked: true },
          'layout.iconSize': { value: null, locked: true },
          'navbar.height': { value: 'tall', locked: false },
        },
      });
      request.flush({ settings: request.request.body.settings });
      await vi.waitFor(() => expect(toasts()).toEqual(['The organization defaults were saved.']));
      await askedAgain();
      await refresh();

      expect(buttonByName(element, 'Save').disabled).toBe(true);
      expect(textOf(element)).toContain('Everything you see here is saved.');
    });

    it('asks for what applies to the person who saved it again, so that their own screens show the new defaults and locks', async () => {
      const { element, refresh, sync } = await render();
      await choose(element, refresh, 'Corners', 'Round');
      await lock(element, refresh, 'Corners');

      buttonByName(element, 'Save').click();
      const request = await nextSave();
      request.flush({ settings: request.request.body.settings });
      await askedAgain({ values: { 'layout.radius': 'round' }, defaults: { 'layout.radius': 'round' }, locked: ['layout.radius'] });

      expect(sync.isLocked('layout.radius')).toBe(true);
    });

    it('takes a default away, and a lock, and the setting is then not said anything about', async () => {
      const { element, refresh } = await render({ 'layout.radius': { value: 'round', locked: true }, 'navbar.height': { value: 'tall', locked: false } });

      await lock(element, refresh, 'Corners');
      buttonByName(element, 'Remove the default of Corners').click();
      await refresh();
      expect(chosen(element, 'Corners')).toEqual([]);

      buttonByName(element, 'Save').click();
      const request = await nextSave();

      expect(request.request.body).toEqual({ settings: { 'navbar.height': { value: 'tall', locked: false } } });
      request.flush({ settings: request.request.body.settings });
      await askedAgain();
    });

    it('goes back to what the server holds when the person discards', async () => {
      const { element, refresh } = await render({ 'layout.radius': { value: 'round', locked: false } });
      await choose(element, refresh, 'Corners', 'Sharp');
      await lock(element, refresh, 'Corners');

      buttonByName(element, 'Discard changes').click();
      await refresh();

      expect(chosen(element, 'Corners')).toEqual(['Round']);
      expect((row(element, 'Corners').querySelector('erp-checkbox input') as HTMLInputElement).checked).toBe(false);
      expect(buttonByName(element, 'Save').disabled).toBe(true);
    });

    it('says the words of the server beside the setting they are about, and keeps the changes', async () => {
      const { element, refresh } = await render();
      await choose(element, refresh, 'Corners', 'Round');

      buttonByName(element, 'Save').click();
      (await nextSave()).flush(
        { status: 400, code: 'validation_failed', detail: 'One or more validation errors occurred.', errors: { 'settings.layout.radius': ['Choose sharp, default or round.'] } },
        { status: 400, statusText: 'Bad Request' },
      );
      await vi.waitFor(() => expect(textOf(row(element, 'Corners'))).toContain('Corners: Choose sharp, default or round.'));

      expect(textOf(element)).toContain('The defaults were not saved');
      expect(toasts()).toEqual([]);
      expect(chosen(element, 'Corners')).toEqual(['Round']);
      expect(buttonByName(element, 'Save').disabled).toBe(false);
    });

    it('lets the words go when the setting is changed again', async () => {
      const { element, refresh } = await render();
      await choose(element, refresh, 'Corners', 'Round');
      buttonByName(element, 'Save').click();
      (await nextSave()).flush(
        { status: 400, code: 'validation_failed', detail: 'Fix it.', errors: { 'settings.layout.radius': ['Choose sharp, default or round.'] } },
        { status: 400, statusText: 'Bad Request' },
      );
      await vi.waitFor(() => expect(textOf(row(element, 'Corners'))).toContain('Choose sharp'));

      await choose(element, refresh, 'Corners', 'Sharp');

      expect(textOf(row(element, 'Corners'))).not.toContain('Choose sharp');
    });

    it('says what no setting can take above the settings', async () => {
      const { element, refresh } = await render();
      await choose(element, refresh, 'Corners', 'Round');

      buttonByName(element, 'Save').click();
      (await nextSave()).flush({ status: 503, code: 'service_unavailable', detail: 'The service is unavailable.' }, { status: 503, statusText: 'Unavailable' });
      await vi.waitFor(() => expect(textOf(element)).toContain('The defaults were not saved'));

      expect(textOf(element)).toContain('The service is unavailable.');
    });

    it('says the lock the server refused, which the screen never sends, as it says anything else', async () => {
      const { element, refresh } = await render();
      await choose(element, refresh, 'Corners', 'Round');

      buttonByName(element, 'Save').click();
      (await nextSave()).flush(
        { status: 400, code: 'settings.not_lockable', detail: 'Some of these settings cannot be locked.', errors: { 'settings.typography.scale': ['Cannot be locked.'] } },
        { status: 400, statusText: 'Bad Request' },
      );
      await vi.waitFor(() => expect(textOf(row(element, 'Text size'))).toContain('Text size: Cannot be locked.'));
    });
  });

  describe('the colours', () => {
    it('are held to what can be read, like a person\'s own: unreadable defaults are not saved, and the person is told which and what to do', async () => {
      const { element, refresh } = await render();

      typeInto(fieldByLabel(element, 'Page background'), '#ffffff');
      await refresh();
      typeInto(fieldByLabel(element, 'Text colour'), '#fafafa');
      await refresh();

      expect(textOf(element)).toContain('These colours cannot be read, so they cannot be saved');
      expect(textOf(element)).toMatch(/Text on the background is \d+\.\d+:1; 4\.5:1 is needed\. Make the text darker\./);
      expect(textOf(element)).toContain('Some colours cannot be read, so these changes cannot be saved yet.');
      expect(buttonByName(element, 'Save').disabled).toBe(true);

      typeInto(fieldByLabel(element, 'Text colour'), '#111827');
      await refresh();

      expect(textOf(element)).not.toContain('These colours cannot be read');
      expect(textOf(element)).not.toContain('these changes cannot be saved yet');
      expect(buttonByName(element, 'Save').disabled).toBe(false);
    });

    it('are saved as defaults, and can be locked', async () => {
      const { element, refresh } = await render();

      typeInto(fieldByLabel(element, 'Brand colour'), '#0d9488');
      await refresh();
      await lock(element, refresh, 'Brand colour');
      buttonByName(element, 'Save').click();
      const request = await nextSave();

      expect(request.request.body).toEqual({ settings: { 'appearance.primary': { value: '#0d9488', locked: true } } });
      request.flush({ settings: request.request.body.settings });
      await askedAgain();
    });

    it('can be cleared, and then the organization says nothing about them', async () => {
      const { element, refresh } = await render({ 'appearance.accent': { value: '#facc15', locked: false } });
      expect(fieldByLabel(element, 'Accent colour').value).toBe('#facc15');

      element.querySelector<HTMLButtonElement>('[role="group"][aria-label="Accent colour"] button[aria-label="Use the built-in colour"]')?.click();
      await refresh();

      expect(fieldByLabel(element, 'Accent colour').value).toBe('');
      expect(textOf(row(element, 'Accent colour'))).toContain('No default');
    });
  });

  describe('a person who may only look', () => {
    beforeEach(() => granted.delete(SETTINGS_PERMISSIONS.organizationDefaults.edit));

    it('sees what the organization says, as words, and cannot change anything or save', async () => {
      const { element } = await render({ 'layout.radius': { value: 'round', locked: true } });

      expect(textOf(element)).toContain('You can look at the organization defaults. You may not change them.');
      expect(textOf(row(element, 'Corners'))).toContain('Round');
      expect(row(element, 'Corners').querySelector('[role="radio"]')).toBeNull();
      expect(row(element, 'Corners').querySelector('erp-checkbox input')).not.toBeNull();
      expect([...element.querySelectorAll('button')].some((button) => button.textContent?.trim() === 'Save')).toBe(false);
      expect(element.querySelector('button[aria-label^="Remove the default"]')).toBeNull();
    });
  });

  describe('leaving', () => {
    it('is asked about when there are changes that were not saved, and not otherwise', async () => {
      const { element, refresh, page } = await render();
      expect(page.hasUnsavedChanges()).toBe(false);

      await choose(element, refresh, 'Corners', 'Round');
      expect(page.hasUnsavedChanges()).toBe(true);

      buttonByName(element, 'Discard changes').click();
      await refresh();
      expect(page.hasUnsavedChanges()).toBe(false);
    });

    it('is not asked about while it is still loading', async () => {
      await harness.signIn();
      const fixture = TestBed.createComponent(OrganizationDefaultsPage);
      fixture.detectChanges();

      expect(fixture.componentInstance.hasUnsavedChanges()).toBe(false);
      http().expectOne(DEFAULTS).flush({ settings: {} });
      await settle();
    });
  });

  describe('the organization\'s themes', () => {
    it('are on a tab of their own, which asks for them only when it is opened', async () => {
      const { element, refresh } = await render();
      http().expectNone(THEMES);

      const tab = [...element.querySelectorAll<HTMLButtonElement>('[role="tab"]')].find((candidate) => candidate.textContent?.includes('Organization themes')) as HTMLButtonElement;
      tab.click();
      await refresh();
      http().expectOne(THEMES).flush([{ id: 9, name: 'Northwind', scope: 'organization', values: { 'appearance.primary': '#e11d48' }, version: 1 }]);
      await settle();
      await refresh();

      expect(textOf(element)).toContain('Northwind');
      expect(textOf(element)).toContain('Share the current look');
      expect(textOf(element)).not.toContain('Only you');
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element, refresh } = await render({ 'layout.radius': { value: 'round', locked: true } });
    await expectNoAxeViolations(element);

    typeInto(fieldByLabel(element, 'Page background'), '#ffffff');
    await refresh();
    typeInto(fieldByLabel(element, 'Text colour'), '#fafafa');
    await refresh();
    await expectNoAxeViolations(element);
  });
});
