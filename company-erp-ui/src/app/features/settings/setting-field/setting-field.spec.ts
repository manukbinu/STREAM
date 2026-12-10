import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { APPEARANCE_STORAGE } from '@erp/theme';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { settingOf, type SettingDefinition } from '../appearance-settings';
import { MemoryStorage, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { LOCKED_NOTE, SettingField } from './setting-field';

@Component({
  imports: [SettingField],
  template: `
    <erp-setting-field
      [setting]="setting()"
      [(value)]="value"
      [locked]="locked()"
      [disabled]="disabled()"
      [readonly]="readonly()"
      [base]="base()"
      [against]="against()"
      [againstLabel]="againstLabel()"
      [note]="note()"
    />
  `,
})
class Host {
  readonly setting = signal<SettingDefinition>(settingOf('layout.radius'));
  readonly value = signal<string | null>('default');
  readonly locked = signal(false);
  readonly disabled = signal(false);
  readonly readonly = signal(false);
  readonly base = signal<string | null>(null);
  readonly against = signal<string | null>(null);
  readonly againstLabel = signal<string | undefined>(undefined);
  readonly note = signal<string | undefined>(undefined);
}

describe('SettingField', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [{ provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() }] }));

  afterEach(clearAppearanceFromPage);

  async function render(key?: Parameters<typeof settingOf>[0], value: string | null = 'default') {
    const fixture = TestBed.createComponent(Host);
    const host = fixture.componentInstance;
    if (key !== undefined) {
      host.setting.set(settingOf(key));
    }
    host.value.set(value);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, host, element };
  }

  const radios = (element: HTMLElement) => [...element.querySelectorAll<HTMLButtonElement>('[role="radio"]')];
  /** The line of help under a control: the library's own for most of them, the select's message line for a list. */
  const hint = (element: HTMLElement) => (element.querySelector('.hint') ?? element.querySelector('erp-select .message'))?.textContent?.trim();

  describe('a few choices', () => {
    it('shows what the setting is called, what it does, every choice and the one that is chosen', async () => {
      const { element } = await render();

      expect(element.querySelector('label')?.textContent?.trim()).toBe('Corners');
      expect(hint(element)).toBe('How round the corners of cards, buttons and fields are.');
      expect(radios(element).map((radio) => radio.textContent?.trim())).toEqual(['Sharp', 'Default', 'Round']);
      expect(radios(element).filter((radio) => radio.getAttribute('aria-checked') === 'true').map((radio) => radio.textContent?.trim())).toEqual(['Default']);
    });

    it('says what the person chose, and follows what the screen says it is', async () => {
      const { fixture, host, element } = await render();

      radios(element)[2].click();
      await settle();
      expect(host.value()).toBe('round');

      host.value.set('sharp');
      fixture.detectChanges();
      await settle();
      expect(radios(element)[0].getAttribute('aria-checked')).toBe('true');
    });

    it('shows a setting that has pictures for its choices with them', async () => {
      const { element } = await render('sidebar.state', 'expanded');

      expect(radios(element)).toHaveLength(3);
      expect(radios(element).every((radio) => radio.querySelector('erp-icon') !== null)).toBe(true);
    });

    it('shows words of its own under the control instead of what the setting does', async () => {
      const { fixture, host, element } = await render();
      host.note.set('Something to look at.');
      fixture.detectChanges();
      await settle();

      expect(hint(element)).toBe('Something to look at.');
    });

    it('is switched off, with its value and the words that say whose it is, when the organization has set it for everybody', async () => {
      const { fixture, host, element } = await render('layout.radius', 'round');
      host.locked.set(true);
      fixture.detectChanges();
      await settle();

      expect(LOCKED_NOTE).toBe('Set by your organization');
      expect(hint(element)).toBe('Set by your organization: Round');
      expect(radios(element).every((radio) => radio.disabled)).toBe(true);
      expect(radios(element)[2].getAttribute('aria-checked')).toBe('true');

      radios(element)[0].click();
      await settle();
      expect(host.value()).toBe('round');
    });

    it('says whose it is before anything else, even when there is a note', async () => {
      const { fixture, host, element } = await render();
      host.locked.set(true);
      host.note.set('Something else.');
      fixture.detectChanges();
      await settle();

      expect(hint(element)).toBe('Set by your organization: Default');
    });

    it('says only whose it is when no option is chosen, which is what the application\'s own default being all there is looks like', async () => {
      const { fixture, host, element } = await render('layout.radius', null);
      host.locked.set(true);
      fixture.detectChanges();
      await settle();

      expect(hint(element)).toBe('Set by your organization');
    });

    it('is switched off, without saying so, when the screen switches it off', async () => {
      const { fixture, host, element } = await render();
      host.disabled.set(true);
      fixture.detectChanges();
      await settle();

      expect(radios(element).every((radio) => radio.disabled)).toBe(true);
      expect(hint(element)).not.toBe('Set by your organization');
    });

    it('only shows the value, in words, when the person may look and not change', async () => {
      const { fixture, host, element } = await render('layout.radius', 'round');
      host.readonly.set(true);
      fixture.detectChanges();
      await settle();

      expect(radios(element)).toHaveLength(0);
      expect(element.textContent).toContain('Round');
    });

    it('has nothing an accessibility check can fault', async () => {
      const { fixture, host, element } = await render();
      await expectNoAxeViolations(element);

      host.locked.set(true);
      fixture.detectChanges();
      await settle();
      await expectNoAxeViolations(element);
    });
  });

  describe('a colour', () => {
    it('shows its name, what it does, the colour chosen and the presets to choose from', async () => {
      const { element } = await render('appearance.primary', '#7c3aed');

      expect(element.querySelector('label')?.textContent?.trim()).toBe('Brand colour');
      expect(hint(element)).toContain('Buttons, links and highlights');
      expect((element.querySelector('input[type="text"]') as HTMLInputElement).value).toBe('#7c3aed');
      expect(element.querySelectorAll('[role="radio"]').length).toBeGreaterThan(3);
    });

    it('says the colour the person chose, and none is a built-in colour', async () => {
      const { host, element } = await render('appearance.primary', null);
      const field = element.querySelector('input[type="text"]') as HTMLInputElement;

      field.value = '#0d9488';
      field.dispatchEvent(new Event('input', { bubbles: true }));
      await settle();
      expect(host.value()).toBe('#0d9488');
    });

    it('can be put back to the built-in colour when the organization chose none, and not when it is already nothing', async () => {
      const { fixture, host, element } = await render('appearance.accent', '#facc15');
      const clear = () => element.querySelector<HTMLButtonElement>('button[aria-label="Use the built-in colour"]');

      expect(clear()).not.toBeNull();
      clear()?.click();
      await settle();
      expect(host.value()).toBeNull();

      fixture.detectChanges();
      await settle();
      expect(clear()).toBeNull();
    });

    it('goes back to the organization\'s colour, in words that say so, and cannot be put back once it is it', async () => {
      const { fixture, host, element } = await render('appearance.accent', '#facc15');
      host.base.set('#0d9488');
      fixture.detectChanges();
      await settle();
      const restore = () => [...element.querySelectorAll('button')].find((button) => button.textContent?.trim() === "Use your organization's colour");

      expect(element.querySelector('button[aria-label="Use the built-in colour"]')).toBeNull();
      expect(restore()).toBeDefined();
      restore()?.click();
      await settle();
      expect(host.value()).toBe('#0d9488');

      fixture.detectChanges();
      await settle();
      expect(restore()).toBeUndefined();
    });

    it('is switched off, with its colour, when the organization has set it for everybody', async () => {
      const { fixture, host, element } = await render('appearance.primary', '#0d9488');
      host.locked.set(true);
      fixture.detectChanges();
      await settle();

      expect((element.querySelector('input[type="text"]') as HTMLInputElement).disabled).toBe(true);
      expect(hint(element)).toBe('Set by your organization');
    });

    it('says how well it reads on the colour it is for, in words', async () => {
      const { fixture, host, element } = await render('appearance.text', '#3a2a10');
      host.against.set('#ffffff');
      host.againstLabel.set('the page');
      fixture.detectChanges();
      await settle();

      expect(element.textContent).toMatch(/\d+\.\d:1/);
      expect(element.textContent).toContain('passes AA');
    });

    it('has nothing an accessibility check can fault', async () => {
      const { element } = await render('appearance.primary', '#7c3aed');

      await expectNoAxeViolations(element);
    });
  });

  describe('a list of typefaces', () => {
    const trigger = () => document.querySelector<HTMLButtonElement>('erp-setting-field .trigger') as HTMLButtonElement;
    const options = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];

    it('names each in its own face, and brings their files in so that they can be drawn', async () => {
      await render('typography.family', 'inter');

      trigger().click();
      await settle();

      expect(options().map((option) => option.querySelector('.option-label')?.textContent?.trim())).toEqual([
        'System font',
        'Inter',
        'Source Sans 3',
        'Noto Sans',
        'Open Sans',
        'Nunito Sans',
      ]);
      expect((options()[1].querySelector('.option-label') as HTMLElement).style.fontFamily).toContain('Inter Variable');
      expect((options()[0].querySelector('.option-label') as HTMLElement).style.fontFamily).toContain('--erp-font-family-system');
      expect([...document.head.querySelectorAll('link[data-erp-font]')].map((link) => link.getAttribute('data-erp-font'))).toEqual(
        expect.arrayContaining(['inter', 'source-sans-3', 'noto-sans', 'open-sans', 'nunito-sans']),
      );
    });

    it('shows the chosen one in its face and says what the person chose', async () => {
      const { host } = await render('typography.family', 'inter');
      expect(trigger().textContent).toContain('Inter');

      trigger().click();
      await settle();
      options()[3].click();
      await settle();

      expect(host.value()).toBe('noto-sans');
    });

    it('is switched off, with its value, when the organization has set it for everybody', async () => {
      const { fixture, host, element } = await render('typography.family', 'open-sans');
      host.locked.set(true);
      fixture.detectChanges();
      await settle();

      expect(trigger().disabled).toBe(true);
      expect(trigger().textContent).toContain('Open Sans');
      expect(hint(element)).toBe('Set by your organization: Open Sans');
    });

    it('has nothing an accessibility check can fault', async () => {
      const { element } = await render('typography.family', 'inter');

      await expectNoAxeViolations(element);
    });
  });
});
