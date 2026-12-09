import { TestBed } from '@angular/core/testing';
import { AppearanceSync } from '@erp/layout';
import { APPEARANCE_STORAGE, ThemeService } from '@erp/theme';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { MemoryStorage, fakeAppearanceSync } from '../settings-testing';
import { TypographyPage } from './typography';

describe('TypographyPage', () => {
  beforeEach(() =>
    TestBed.configureTestingModule({
      providers: [
        { provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() },
        { provide: AppearanceSync, useValue: fakeAppearanceSync() },
      ],
    }),
  );

  afterEach(() => ['data-theme', 'data-density', 'data-effects', 'style'].forEach((attribute) => document.documentElement.removeAttribute(attribute)));

  async function render() {
    const fixture = TestBed.createComponent(TypographyPage);
    fixture.detectChanges();
    // `ngModel` writes its value on the next microtask: wait for it, as a person would see it.
    await fixture.whenStable();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const choose = (name: string) => {
      [...element.querySelectorAll<HTMLElement>('[role="radio"]')].find((option) => option.textContent?.trim() === name)?.click();
      fixture.detectChanges();
    };
    return { element, choose, theme: TestBed.inject(ThemeService) };
  }

  it('offers four sizes and has the current one chosen', async () => {
    const { element } = await render();

    expect([...element.querySelectorAll('[role="radio"]')].map((option) => option.textContent?.trim())).toEqual(['Small', 'Default', 'Large', 'Larger']);
    expect(element.querySelector('[role="radio"][aria-checked="true"]')?.textContent?.trim()).toBe('Default');
  });

  it('makes the text of the whole application larger or smaller, live', async () => {
    const { choose, theme } = await render();

    choose('Large');
    expect(theme.textScale()).toBe('large');
    expect(document.documentElement.style.getPropertyValue('--erp-text-scale')).toBe('1.125');

    choose('Small');
    expect(document.documentElement.style.getPropertyValue('--erp-text-scale')).toBe('0.875');

    choose('Default');
    expect(document.documentElement.style.getPropertyValue('--erp-text-scale')).toBe('');
  });

  it('has nothing an accessibility check can fault', async () => {
    await expectNoAxeViolations((await render()).element);
  });
});
