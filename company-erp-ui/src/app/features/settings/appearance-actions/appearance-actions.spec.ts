import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { PreferenceKey } from '@erp/core';
import { ThemeService } from '@erp/theme';
import { ConfirmService, NotificationService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { PREFERENCES_URL, appearanceHarness, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { AppearanceActions } from './appearance-actions';

const TYPOGRAPHY: readonly PreferenceKey[] = ['typography.family', 'typography.scale', 'typography.weight'];

describe('AppearanceActions', () => {
  const ask = vi.fn();
  let harness: ReturnType<typeof appearanceHarness>;

  beforeEach(() => {
    harness = appearanceHarness();
    ask.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({ providers: [...harness.providers, { provide: ConfirmService, useValue: { ask } }] });
  });

  afterEach(() => {
    harness.ready.set(false);
    TestBed.inject(HttpTestingController).verify();
    clearAppearanceFromPage();
  });

  const http = () => TestBed.inject(HttpTestingController);

  async function render(keys: readonly PreferenceKey[] = TYPOGRAPHY, noun?: string) {
    const fixture = TestBed.createComponent(AppearanceActions);
    fixture.componentRef.setInput('keys', keys);
    if (noun !== undefined) {
      fixture.componentRef.setInput('noun', noun);
    }
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const refresh = async () => {
      fixture.detectChanges();
      await settle();
    };
    return { fixture, element, refresh };
  }

  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
  const nextPut = () => vi.waitFor(() => http().expectOne(PREFERENCES_URL));

  it('says everything is saved when nothing has changed, and has nothing to save or discard', async () => {
    await harness.signIn();
    const { element } = await render();

    expect(textOf(element)).toContain('Everything you see here is saved to your account.');
    expect(buttonByName(element, 'Save').disabled).toBe(true);
    expect(buttonByName(element, 'Discard changes').disabled).toBe(true);
    expect(buttonByName(element, 'Reset to defaults').disabled).toBe(false);
  });

  it('says there are changes not saved yet, and can keep them, and says so', async () => {
    const sync = await harness.signIn({ own: { 'appearance.mode': 'dark' } });
    const { element, refresh } = await render();

    sync.preview('typography.scale', 'large');
    await refresh();
    expect(textOf(element)).toContain('You have changes that are not saved yet.');
    expect(buttonByName(element, 'Save').disabled).toBe(false);

    buttonByName(element, 'Save').click();
    const request = await nextPut();
    expect(request.request.body).toEqual({ settings: { 'appearance.mode': 'dark', 'typography.scale': 'large' } });
    request.flush({ settings: request.request.body.settings });
    await vi.waitFor(() => expect(toasts()).toEqual(['Your appearance settings were saved.']));
    await refresh();

    expect(textOf(element)).toContain('Everything you see here is saved to your account.');
  });

  it('calls its settings by the name of its screen', async () => {
    const sync = await harness.signIn();
    const { element, refresh } = await render(TYPOGRAPHY, 'typography');
    sync.preview('typography.weight', 'medium');
    await refresh();

    buttonByName(element, 'Save').click();
    (await nextPut()).flush({ settings: { 'typography.weight': 'medium' } });

    await vi.waitFor(() => expect(toasts()).toEqual(['Your typography settings were saved.']));
  });

  it('throws a preview away when asked', async () => {
    const sync = await harness.signIn();
    const { element, refresh } = await render();
    sync.preview('typography.scale', 'large');
    await refresh();

    buttonByName(element, 'Discard changes').click();
    await refresh();

    expect(TestBed.inject(ThemeService).textScale()).toBe('default');
    expect(sync.hasUnsavedChanges()).toBe(false);
    expect(buttonByName(element, 'Save').disabled).toBe(true);
  });

  it('says why when the server refuses it, and keeps the preview', async () => {
    const sync = await harness.signIn();
    const { element, refresh } = await render();
    sync.preview('typography.scale', 'large');
    await refresh();

    buttonByName(element, 'Save').click();
    (await nextPut()).flush({ status: 400, code: 'bad_request', detail: 'That is not allowed.' }, { status: 400, statusText: 'Bad Request' });
    await vi.waitFor(() => expect(textOf(element)).toContain('That is not allowed.'));

    expect(sync.hasUnsavedChanges()).toBe(true);
    expect(toasts()).toEqual([]);
  });

  it('cannot save colours that cannot be read, and says so', async () => {
    const sync = await harness.signIn();
    const { element, refresh } = await render();
    TestBed.inject(ThemeService).patch({ seeds: { background: '#ffffff', text: '#fafafa' } });
    await refresh();

    expect(sync.hasUnsavedChanges()).toBe(true);
    expect(buttonByName(element, 'Save').disabled).toBe(true);
    expect(textOf(element)).toContain('Some colours cannot be read');
    expect(buttonByName(element, 'Discard changes').disabled).toBe(false);
  });

  describe('going back to the defaults', () => {
    it('asks first, and does nothing when the person says no', async () => {
      await harness.signIn({ own: { 'typography.scale': 'large' } });
      const { element } = await render();

      ask.mockResolvedValueOnce(false);
      buttonByName(element, 'Reset to defaults').click();
      await vi.waitFor(() => expect(ask).toHaveBeenCalledOnce());
      await settle();

      http().expectNone(PREFERENCES_URL);
      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Go back to the defaults?', confirmLabel: 'Reset to defaults', tone: 'danger' }));
      expect(TestBed.inject(ThemeService).textScale()).toBe('large');
    });

    it('forgets what the person chose for this screen, and keeps the rest', async () => {
      await harness.signIn({ own: { 'typography.scale': 'large', 'appearance.mode': 'dark' } });
      const { element } = await render(TYPOGRAPHY, 'typography');

      buttonByName(element, 'Reset to defaults').click();
      const request = await nextPut();
      expect(request.request.body).toEqual({ settings: { 'appearance.mode': 'dark' } });
      request.flush({ settings: request.request.body.settings });

      await vi.waitFor(() => expect(toasts()).toEqual(['Your typography settings were reset.']));
      expect(TestBed.inject(ThemeService).textScale()).toBe('default');
      expect(TestBed.inject(ThemeService).mode()).toBe('dark');
    });

    it('works whatever is on screen, even colours that could not be saved', async () => {
      await harness.signIn({ own: { 'appearance.mode': 'dark' } });
      const { element, refresh } = await render(['appearance.mode', 'appearance.background', 'appearance.text']);
      TestBed.inject(ThemeService).patch({ seeds: { background: '#ffffff', text: '#fafafa' } });
      await refresh();
      expect(buttonByName(element, 'Save').disabled).toBe(true);

      buttonByName(element, 'Reset to defaults').click();
      (await nextPut()).flush({ settings: {} });
      await vi.waitFor(() => expect(toasts()).toEqual(['Your appearance settings were reset.']));
      await refresh();

      expect(TestBed.inject(ThemeService).canSave()).toBe(true);
      expect(textOf(element)).toContain('Everything you see here is saved to your account.');
    });

    it('says why when the server refuses', async () => {
      await harness.signIn({ own: { 'typography.scale': 'large' } });
      const { element } = await render();

      buttonByName(element, 'Reset to defaults').click();
      (await nextPut()).flush({ status: 503, code: 'service_unavailable', detail: 'The service is unavailable.' }, { status: 503, statusText: 'Unavailable' });

      await vi.waitFor(() => expect(textOf(element)).toContain('The service is unavailable.'));
      expect(TestBed.inject(ThemeService).textScale()).toBe('large');
    });

    it('is not offered where the organization has set everything', async () => {
      await harness.signIn({ locked: [...TYPOGRAPHY.filter((key) => key !== 'typography.scale')], defaults: { 'typography.family': 'inter', 'typography.weight': 'medium' } });
      const { element } = await render(['typography.family', 'typography.weight']);

      expect(buttonByName(element, 'Reset to defaults').disabled).toBe(true);
      expect(textOf(element)).toContain('Everything on this page is set by your organization.');
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    const sync = await harness.signIn();
    const { element, refresh } = await render();
    await expectNoAxeViolations(element);

    sync.preview('typography.scale', 'large');
    await refresh();
    await expectNoAxeViolations(element);
  });
});
