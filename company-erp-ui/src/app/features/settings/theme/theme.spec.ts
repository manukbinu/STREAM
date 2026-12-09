import { TestBed } from '@angular/core/testing';
import { AppearanceSync } from '@erp/layout';
import { APPEARANCE_STORAGE, BRAND_PRESETS, ThemeService } from '@erp/theme';
import { ConfirmService, NotificationService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../../testing/dom';
import { MemoryStorage, fakeAppearanceSync } from '../settings-testing';
import { ThemePage } from './theme';

describe('ThemePage', () => {
  const sync = fakeAppearanceSync();
  const ask = vi.fn();

  beforeEach(() => {
    sync.hasUnsavedChanges.set(false);
    sync.save.mockClear();
    sync.revert.mockClear();
    sync.resetToDefaults.mockClear();
    ask.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({
      providers: [
        { provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() },
        { provide: AppearanceSync, useValue: sync },
        { provide: ConfirmService, useValue: { ask } },
      ],
    });
  });

  afterEach(() => {
    const root = document.documentElement;
    ['data-theme', 'data-density', 'data-effects', 'style'].forEach((attribute) => root.removeAttribute(attribute));
  });

  async function render() {
    const fixture = TestBed.createComponent(ThemePage);
    fixture.detectChanges();
    // `ngModel` writes its value on the next microtask: wait for it, as a person would see it.
    await fixture.whenStable();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const click = (name: string) => {
      const target = [...element.querySelectorAll<HTMLElement>('button,[role="radio"]')].find(
        (candidate) => candidate.getAttribute('aria-label') === name || candidate.textContent?.trim() === name,
      );
      if (!target) {
        throw new Error(`Nothing called "${name}"`);
      }
      target.click();
      fixture.detectChanges();
    };
    return { fixture, element, click, theme: TestBed.inject(ThemeService) };
  }

  it('shows what is in force now', async () => {
    const { element } = await render();
    expect(headingText(element)).toBe('Theme');
    expect(element.querySelector('[role="radio"][aria-checked="true"]')?.textContent?.trim()).toBe('Match my device');

    TestBed.inject(ThemeService).setMode('dark');
    const { element: again } = await render();

    expect(again.querySelector('[role="radio"][aria-checked="true"]')?.textContent?.trim()).toBe('Dark');
  });

  it('changes the theme, live, for the whole application', async () => {
    const { click, theme } = await render();

    click('Dark');
    expect(theme.mode()).toBe('dark');
    expect(document.documentElement.getAttribute('data-theme')).toBe('dark');

    click('Light');
    expect(theme.mode()).toBe('light');
  });

  it('changes the brand colour, and choosing the built-in one is the same as choosing none', async () => {
    const { click, theme } = await render();
    const [builtIn, second] = BRAND_PRESETS;

    click(second.name);
    expect(theme.primarySeed()).toBe(second.seed);

    click(builtIn.name);
    expect(theme.primarySeed()).toBeNull();
  });

  it('changes how many effects the interface uses', async () => {
    const { click, theme } = await render();

    click('Reduced');
    expect(theme.effects()).toBe('reduced');
    click('Off');
    expect(theme.effects()).toBe('off');
  });

  it('keeps the changes when asked, and says so', async () => {
    const { fixture, element } = await render();
    const notifications = TestBed.inject(NotificationService);
    sync.hasUnsavedChanges.set(true);
    fixture.detectChanges();

    buttonByName(element, 'Save').click();
    await vi.waitFor(() => expect(notifications.toasts().length).toBe(1));

    expect(sync.save).toHaveBeenCalledOnce();
  });

  it('cannot save, or discard, what has not changed', async () => {
    const { element } = await render();

    expect(buttonByName(element, 'Save').disabled).toBe(true);
    expect(buttonByName(element, 'Discard changes').disabled).toBe(true);
  });

  it('throws a preview away when asked', async () => {
    const { fixture, element } = await render();
    sync.hasUnsavedChanges.set(true);
    fixture.detectChanges();

    buttonByName(element, 'Discard changes').click();

    expect(sync.revert).toHaveBeenCalledOnce();
  });

  it('says why when the server refuses it', async () => {
    const { fixture, element } = await render();
    sync.hasUnsavedChanges.set(true);
    sync.save.mockResolvedValueOnce({ ok: false, error: { message: 'That colour is not allowed.' } as never });
    fixture.detectChanges();

    buttonByName(element, 'Save').click();

    await vi.waitFor(() => {
      fixture.detectChanges();
      expect(textOf(element)).toContain('That colour is not allowed.');
    });
  });

  it('goes back to the defaults only after asking, and not when the person says no', async () => {
    const { element } = await render();

    ask.mockResolvedValueOnce(false);
    buttonByName(element, 'Reset to defaults').click();
    await vi.waitFor(() => expect(ask).toHaveBeenCalledOnce());
    expect(sync.resetToDefaults).not.toHaveBeenCalled();

    buttonByName(element, 'Reset to defaults').click();
    await vi.waitFor(() => expect(sync.resetToDefaults).toHaveBeenCalledOnce());
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element } = await render();

    await expectNoAxeViolations(element);
  });
});
