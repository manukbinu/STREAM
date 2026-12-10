import { HttpTestingController, type TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ThemeService } from '@erp/theme';
import { ConfirmService, NotificationService, PERMISSION_CHECKER } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { appearanceHarness, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { SETTINGS_PERMISSIONS } from '../settings-permissions';
import { CustomThemes, MAX_PERSONAL_THEMES } from './custom-themes';

const THEMES = '/api/v1/settings/themes';

const ocean = { id: 3, name: 'Ocean', scope: 'personal', values: { 'appearance.mode': 'dark', 'appearance.depth': 'strong', 'appearance.effects': 'full', 'appearance.primary': '#0d9488', 'appearance.background': '#0f1626', 'appearance.text': '#e8eef7' }, version: 2 };
const paper = { id: 4, name: 'Paper', scope: 'personal', values: { 'appearance.mode': 'light', 'appearance.depth': 'default', 'appearance.effects': 'full' }, version: 1 };
const northwind = { id: 9, name: 'Northwind', scope: 'organization', values: { 'appearance.mode': 'light', 'appearance.depth': 'subtle', 'appearance.effects': 'reduced', 'appearance.primary': '#e11d48' }, version: 1 };

describe('CustomThemes', () => {
  const ask = vi.fn();
  const granted = new Set<string>();
  let harness: ReturnType<typeof appearanceHarness>;

  beforeEach(() => {
    harness = appearanceHarness();
    ask.mockReset().mockResolvedValue(true);
    granted.clear();
    TestBed.configureTestingModule({
      providers: [...harness.providers, { provide: ConfirmService, useValue: { ask } }, { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => granted.has(code) } }],
    });
  });

  afterEach(() => {
    document.querySelectorAll('.cdk-overlay-container > *').forEach((element) => element.remove());
    harness.ready.set(false);
    TestBed.inject(HttpTestingController).verify();
    clearAppearanceFromPage();
  });

  const http = () => TestBed.inject(HttpTestingController);
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);

  async function render(themes: readonly unknown[] = [ocean, paper, northwind], kind: 'all' | 'organization' = 'all', said: Parameters<typeof harness.signIn>[0] = {}) {
    const sync = await harness.signIn(said);
    const fixture = TestBed.createComponent(CustomThemes);
    fixture.componentRef.setInput('kind', kind);
    fixture.detectChanges();
    http().expectOne(THEMES).flush(themes);
    await settle();
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const refresh = async () => {
      fixture.detectChanges();
      await settle();
    };
    return { sync, fixture, element, refresh, theme: TestBed.inject(ThemeService) };
  }

  /** The modal that is open, with its title and its footer. */
  const modal = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const reload = async (themes: readonly unknown[]): Promise<void> => {
    await vi.waitFor(() => http().expectOne(THEMES).flush(themes));
    await settle();
  };
  const post = (): Promise<TestRequest> => vi.waitFor(() => http().expectOne({ method: 'POST', url: THEMES }));
  /** What each row says, its cells one after the other: "Ocean Only you". */
  const rows = (element: HTMLElement) => [...element.querySelectorAll('tbody tr')].map((row) => [...row.querySelectorAll('th, td')].map((cell) => textOf(cell)).filter(Boolean).join(' '));

  describe('the list', () => {
    it('is the person\'s own themes, then the organization\'s, each with the colours it is made of and who it is for', async () => {
      const { element } = await render();

      expect(rows(element)).toEqual(['Ocean Only you', 'Paper Only you', 'Northwind Everybody']);
      expect(element.querySelectorAll('tbody tr')[0].querySelectorAll('.swatch:not([data-none])')).toHaveLength(3);
      expect(element.querySelectorAll('tbody tr')[1].querySelectorAll('.swatch[data-none]')).toHaveLength(1);
    });

    it('is only the organization\'s on the organization\'s screen', async () => {
      const { element } = await render([ocean, northwind], 'organization');

      expect(rows(element)).toEqual(['Northwind']);
      expect(element.querySelector('th')?.textContent).toContain('Theme');
      expect(textOf(element)).not.toContain('Only you');
    });

    it('says there is none yet, and how to make one', async () => {
      const { element } = await render([]);

      expect(textOf(element)).toContain('No themes yet');
      expect(textOf(element)).toContain('Save the look you have now to use it again later.');
    });

    it('says why it could not be had, and tries again', async () => {
      const sync = await harness.signIn();
      const fixture = TestBed.createComponent(CustomThemes);
      fixture.detectChanges();
      http().expectOne(THEMES).flush({ status: 503, code: 'service_unavailable', detail: 'The service is unavailable.' }, { status: 503, statusText: 'Unavailable' });
      await settle();
      fixture.detectChanges();
      await settle();
      const element = fixture.nativeElement as HTMLElement;

      expect(textOf(element)).toContain('The service is unavailable.');
      expect(sync.hasUnsavedChanges()).toBe(false);

      buttonByName(element, 'Retry').click();
      await reload([ocean]);
      fixture.detectChanges();
      await settle();

      expect(rows(element)).toEqual(['Ocean Only you']);
    });
  });

  describe('applying a theme', () => {
    it('puts its look on screen as a preview, for the whole application, and says it has to be saved to be kept', async () => {
      const { element, sync, theme } = await render();

      buttonByName(element, 'Apply, Ocean').click();

      expect(theme.mode()).toBe('dark');
      expect(theme.depth()).toBe('strong');
      expect(theme.seeds()).toMatchObject({ primary: '#0d9488', background: '#0f1626', text: '#e8eef7' });
      expect(sync.hasUnsavedChanges()).toBe(true);
      expect(toasts()).toEqual(['Ocean is on screen. Save to keep it.']);
    });

    it('is a whole look: a colour the theme does not have is not left from before', async () => {
      const { element, sync, theme } = await render();
      sync.preview('appearance.accent', '#facc15');
      sync.preview('appearance.text', '#111827');

      buttonByName(element, 'Apply, Paper').click();

      expect(theme.seeds()).toMatchObject({ primary: null, secondary: null, accent: null, background: null, text: null });
      expect(theme.mode()).toBe('light');
    });

    it('goes back to the organization\'s colour for a colour the theme does not have', async () => {
      const { element, theme } = await render([paper], 'all', { values: { 'appearance.accent': '#facc15' }, defaults: { 'appearance.accent': '#facc15' } });

      buttonByName(element, 'Apply, Paper').click();

      expect(theme.seeds().accent).toBe('#facc15');
    });

    it('leaves what the organization has set for everybody as it is, and says so', async () => {
      const { element, theme } = await render([ocean], 'all', { values: { 'appearance.mode': 'light' }, defaults: { 'appearance.mode': 'light' }, locked: ['appearance.mode'] });

      buttonByName(element, 'Apply, Ocean').click();

      expect(theme.mode()).toBe('light');
      expect(theme.depth()).toBe('strong');
      expect(toasts()).toEqual(['Ocean is on screen. Save to keep it. Colour theme stays as your organization set it.']);
    });

    it('can apply a theme the organization shares, whoever the person is', async () => {
      const { element, theme } = await render([northwind]);

      buttonByName(element, 'Apply, Northwind').click();

      expect(theme.effects()).toBe('reduced');
      expect(theme.primarySeed()).toBe('#e11d48');
    });
  });

  describe('saving the look on screen', () => {
    it('names it, and keeps its colours, the colour theme, the depth and the effects, for the person only', async () => {
      const { element, sync, theme } = await render([paper]);
      sync.previewMany({ 'appearance.mode': 'dark', 'appearance.primary': '#7c3aed', 'appearance.depth': 'subtle' });
      sync.preview('layout.radius', 'round');
      expect(theme.canSave()).toBe(true);

      buttonByName(element, 'Save the current look').click();
      await settle();
      expect(modal()).not.toBeNull();
      expect(modal().textContent).toContain('Save this look as a theme');
      expect(modal().querySelector('erp-checkbox')).toBeNull();

      typeInto(fieldByLabel(modal(), 'Name'), '  Violet night ');
      buttonByName(modal(), 'Save').click();
      const request = await post();

      expect(request.request.body).toEqual({
        name: 'Violet night',
        scope: 'personal',
        values: { 'appearance.mode': 'dark', 'appearance.depth': 'subtle', 'appearance.effects': 'full', 'appearance.primary': '#7c3aed' },
      });
      request.flush({ id: 11, name: 'Violet night', scope: 'personal', values: request.request.body.values, version: 1 }, { status: 201, statusText: 'Created' });
      await reload([paper, { id: 11, name: 'Violet night', scope: 'personal', values: {}, version: 1 }]);
      await settle();

      expect(rows(element)).toEqual(['Paper Only you', 'Violet night Only you']);
      expect(toasts()).toContain('Theme saved.');
    });

    it('says the name is wanted, and sends nothing, when it is left empty', async () => {
      const { element } = await render([]);

      buttonByName(element, 'Save the current look').click();
      await settle();
      buttonByName(modal(), 'Save').click();
      await settle();

      http().expectNone({ method: 'POST', url: THEMES });
      expect(textOf(modal())).toContain('Name is required');
    });

    it('says the name is taken, beside the name', async () => {
      const { element } = await render([ocean]);

      buttonByName(element, 'Save the current look').click();
      await settle();
      typeInto(fieldByLabel(modal(), 'Name'), 'Ocean');
      buttonByName(modal(), 'Save').click();
      (await post()).flush(
        { status: 409, code: 'theme.name_taken', detail: 'You already have a theme with this name. Choose a different one.', errors: { name: ['You already have a theme with this name. Choose a different one.'] } },
        { status: 409, statusText: 'Conflict' },
      );
      await settle();

      expect(textOf(modal())).toContain('You already have a theme with this name. Choose a different one.');
    });

    it('says in the modal why when the server refuses another, and keeps the modal open', async () => {
      const { element } = await render([ocean]);

      buttonByName(element, 'Save the current look').click();
      await settle();
      typeInto(fieldByLabel(modal(), 'Name'), 'One more');
      buttonByName(modal(), 'Save').click();
      (await post()).flush({ status: 422, code: 'theme.limit_reached', detail: `You can keep at most ${MAX_PERSONAL_THEMES} themes of your own. Delete one to save another.` }, { status: 422, statusText: 'Unprocessable' });
      await settle();

      expect(textOf(modal())).toContain('You can keep at most 20 themes of your own. Delete one to save another.');
    });

    it('is not offered at the limit, and says why before the server has to', async () => {
      const many = Array.from({ length: MAX_PERSONAL_THEMES }, (_, index) => ({ ...paper, id: 100 + index, name: `Theme ${index + 1}` }));
      const { element } = await render([...many, northwind]);

      expect(buttonByName(element, 'Save the current look').disabled).toBe(true);
      expect(textOf(element)).toContain('You can keep at most 20 themes of your own. Delete one to save another.');
    });

    it('does not count the organization\'s themes towards the limit', async () => {
      const many = Array.from({ length: MAX_PERSONAL_THEMES - 1 }, (_, index) => ({ ...paper, id: 100 + index, name: `Theme ${index + 1}` }));
      const { element } = await render([...many, northwind, { ...northwind, id: 10, name: 'Other' }]);

      expect(buttonByName(element, 'Save the current look').disabled).toBe(false);
    });

    it('is not offered while the colours cannot be read, and says why', async () => {
      const { element, refresh, theme } = await render([]);

      theme.patch({ seeds: { background: '#ffffff', text: '#fafafa' } });
      await refresh();

      expect(buttonByName(element, 'Save the current look').disabled).toBe(true);
      expect(textOf(element)).toContain('cannot be read yet');
    });

    it('asks, of a person who may share with everybody, whether to, and then it is for everybody', async () => {
      granted.add(SETTINGS_PERMISSIONS.organizationDefaults.edit);
      const { element } = await render([]);

      buttonByName(element, 'Save the current look').click();
      await settle();
      expect(modal().querySelector('erp-checkbox')).not.toBeNull();

      typeInto(fieldByLabel(modal(), 'Name'), 'For all');
      (modal().querySelector('erp-checkbox input') as HTMLInputElement).click();
      await settle();
      buttonByName(modal(), 'Save').click();

      const request = await post();
      expect(request.request.body).toMatchObject({ name: 'For all', scope: 'organization' });
      request.flush({ id: 12, name: 'For all', scope: 'organization', values: {}, version: 1 }, { status: 201, statusText: 'Created' });
      await reload([{ id: 12, name: 'For all', scope: 'organization', values: {}, version: 1 }]);

      expect(rows(element)).toEqual(['For all Everybody']);
    });
  });

  describe('the organization\'s screen', () => {
    it('shares the look on screen with everybody, without asking whom it is for', async () => {
      granted.add(SETTINGS_PERMISSIONS.organizationDefaults.edit);
      const { element } = await render([ocean], 'organization');

      buttonByName(element, 'Share the current look').click();
      await settle();
      expect(modal().querySelector('erp-checkbox')).toBeNull();
      expect(modal().textContent).toContain('Share this look');

      typeInto(fieldByLabel(modal(), 'Name'), 'House style');
      buttonByName(modal(), 'Save').click();
      const request = await post();

      expect(request.request.body).toMatchObject({ name: 'House style', scope: 'organization' });
      request.flush({ id: 13, name: 'House style', scope: 'organization', values: {}, version: 1 }, { status: 201, statusText: 'Created' });
      await reload([{ id: 13, name: 'House style', scope: 'organization', values: {}, version: 1 }]);

      expect(rows(element)).toEqual(['House style']);
    });

    it('does not count the person\'s own themes towards its limit, which they do not hold', async () => {
      const many = Array.from({ length: MAX_PERSONAL_THEMES }, (_, index) => ({ ...paper, id: 100 + index, name: `Theme ${index + 1}` }));
      const { element } = await render([...many, northwind], 'organization');

      expect(buttonByName(element, 'Share the current look').disabled).toBe(false);
    });
  });

  describe('changing a theme', () => {
    it('renames one of the person\'s own, with the version it was read at', async () => {
      const { element } = await render([ocean, northwind]);

      buttonByName(element, 'Rename, Ocean').click();
      await settle();
      expect(modal().textContent).toContain('Rename theme');
      expect(fieldByLabel(modal(), 'Name').value).toBe('Ocean');

      typeInto(fieldByLabel(modal(), 'Name'), 'Deep sea');
      buttonByName(modal(), 'Save').click();
      const request = await vi.waitFor(() => http().expectOne({ method: 'PUT', url: `${THEMES}/3` }));

      expect(request.request.body).toEqual({ name: 'Deep sea', scope: 'personal', values: ocean.values, version: 2 });
      request.flush({ ...ocean, name: 'Deep sea', version: 3 });
      await reload([{ ...ocean, name: 'Deep sea', version: 3 }, northwind]);

      expect(rows(element)).toEqual(['Deep sea Only you', 'Northwind Everybody']);
      expect(toasts()).toContain('Theme renamed.');
    });

    it('asks first before deleting, and does nothing when the person says no', async () => {
      const { element } = await render([ocean]);
      ask.mockResolvedValueOnce(false);

      buttonByName(element, 'Delete, Ocean').click();
      await vi.waitFor(() => expect(ask).toHaveBeenCalledOnce());
      await settle();

      http().expectNone({ method: 'DELETE', url: `${THEMES}/3` });
      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Delete theme?', confirmLabel: 'Delete', tone: 'danger' }));
      expect(rows(element)).toEqual(['Ocean Only you']);
    });

    it('deletes it, says so, and shows the list without it', async () => {
      const { element } = await render([ocean, paper]);

      buttonByName(element, 'Delete, Ocean').click();
      const request = await vi.waitFor(() => http().expectOne({ method: 'DELETE', url: `${THEMES}/3` }));
      request.flush(null, { status: 204, statusText: 'No Content' });
      await reload([paper]);

      expect(rows(element)).toEqual(['Paper Only you']);
      expect(toasts()).toEqual(['Ocean was deleted.']);
    });

    it('says why when it cannot be deleted, and keeps it', async () => {
      const { element } = await render([ocean]);

      buttonByName(element, 'Delete, Ocean').click();
      const request = await vi.waitFor(() => http().expectOne({ method: 'DELETE', url: `${THEMES}/3` }));
      request.flush({ status: 404, code: 'theme.not_found', detail: 'The theme was not found.' }, { status: 404, statusText: 'Not Found' });
      await settle();

      expect(toasts()).toEqual(['The theme was not found.']);
      expect(rows(element)).toEqual(['Ocean Only you']);
    });

    it('has the organization\'s themes for everybody to apply, and for those who may change the organization\'s defaults to rename and delete', async () => {
      const first = await render([northwind]);
      expect([...first.element.querySelectorAll('button')].map((button) => button.getAttribute('aria-label')).filter((name) => name?.includes('Northwind'))).toEqual(['Apply, Northwind']);
      first.fixture.destroy();
      TestBed.inject(HttpTestingController).verify();

      granted.add(SETTINGS_PERMISSIONS.organizationDefaults.edit);
      const second = TestBed.createComponent(CustomThemes);
      second.detectChanges();
      http().expectOne(THEMES).flush([northwind]);
      await settle();
      second.detectChanges();
      await settle();

      expect([...(second.nativeElement as HTMLElement).querySelectorAll('button')].map((button) => button.getAttribute('aria-label')).filter((name) => name?.includes('Northwind'))).toEqual([
        'Apply, Northwind',
        'Rename, Northwind',
        'Delete, Northwind',
      ]);
    });

    it('says everybody loses it, when it is the organization\'s that is deleted', async () => {
      granted.add(SETTINGS_PERMISSIONS.organizationDefaults.edit);
      const { element } = await render([northwind]);
      ask.mockResolvedValueOnce(false);

      buttonByName(element, 'Delete, Northwind').click();
      await vi.waitFor(() => expect(ask).toHaveBeenCalledOnce());

      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ message: expect.stringContaining('everybody in the organization') }));
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element } = await render();

    await expectNoAxeViolations(element);
  });
});
