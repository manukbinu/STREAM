import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ThemeService } from '@erp/theme';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { appearanceHarness, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import type { PreferenceKey } from '@erp/core';
import { AppearanceField } from './appearance-field';

@Component({ imports: [AppearanceField], template: `<erp-appearance-field [key]="key()" [note]="note()" />` })
class Host {
  readonly key = signal<PreferenceKey>('layout.radius');
  readonly note = signal<string | undefined>(undefined);
}

describe('AppearanceField', () => {
  let harness: ReturnType<typeof appearanceHarness>;

  beforeEach(() => {
    harness = appearanceHarness();
    TestBed.configureTestingModule({ providers: harness.providers });
  });

  afterEach(clearAppearanceFromPage);

  async function render(key: PreferenceKey) {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.key.set(key);
    fixture.detectChanges();
    await settle();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  const radios = (element: HTMLElement) => [...element.querySelectorAll<HTMLButtonElement>('[role="radio"]')];
  const chosen = (element: HTMLElement) => radios(element).find((radio) => radio.getAttribute('aria-checked') === 'true')?.textContent?.trim();

  it('shows what is on screen, and previews what the person chooses, for the whole application, at once', async () => {
    await harness.signIn();
    const { fixture, element } = await render('layout.radius');
    expect(chosen(element)).toBe('Default');

    radios(element)[2].click();
    await settle();
    fixture.detectChanges();
    await settle();

    expect(TestBed.inject(ThemeService).layout().radius).toBe('round');
    expect(document.documentElement.getAttribute('data-radius')).toBe('round');
    expect(chosen(element)).toBe('Round');
  });

  it('follows what the application shows when something else changes it', async () => {
    await harness.signIn({ own: { 'layout.radius': 'sharp' } });
    const { fixture, element } = await render('layout.radius');
    expect(chosen(element)).toBe('Sharp');

    TestBed.inject(ThemeService).patch({ layout: { radius: 'round' } });
    fixture.detectChanges();
    await settle();

    expect(chosen(element)).toBe('Round');
  });

  it('is switched off, with the value that applies, when the organization has set it for everybody', async () => {
    await harness.signIn({ values: { 'layout.radius': 'round' }, defaults: { 'layout.radius': 'round' }, locked: ['layout.radius'] });
    const { element } = await render('layout.radius');

    expect(chosen(element)).toBe('Round');
    expect(radios(element).every((radio) => radio.disabled)).toBe(true);
    expect(element.textContent).toContain('Set by your organization');

    radios(element)[0].click();
    await settle();
    expect(TestBed.inject(ThemeService).layout().radius).toBe('round');
  });

  it('is a colour that goes back to the organization\'s when it is put back', async () => {
    const sync = await harness.signIn({ values: { 'appearance.primary': '#7c3aed' }, defaults: { 'appearance.primary': '#0d9488' }, own: { 'appearance.primary': '#7c3aed' } });
    const { fixture, element } = await render('appearance.primary');
    expect((element.querySelector('input[type="text"]') as HTMLInputElement).value).toBe('#7c3aed');

    [...element.querySelectorAll('button')].find((button) => button.textContent?.trim() === "Use your organization's colour")?.click();
    await settle();
    fixture.detectChanges();
    await settle();

    expect(TestBed.inject(ThemeService).primarySeed()).toBe('#0d9488');
    expect(sync.hasUnsavedChanges()).toBe(true);
    expect((element.querySelector('input[type="text"]') as HTMLInputElement).value).toBe('#0d9488');
  });

  it('says what is wrong with a colour in the words it is given', async () => {
    await harness.signIn();
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.key.set('appearance.text');
    fixture.componentInstance.note.set('Text on the background is 2.1:1; 4.5:1 is needed. Make the text darker.');
    fixture.detectChanges();
    await settle();

    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Make the text darker.');
  });

  it('has nothing an accessibility check can fault', async () => {
    await harness.signIn();
    const { element } = await render('layout.radius');

    await expectNoAxeViolations(element);
  });
});
